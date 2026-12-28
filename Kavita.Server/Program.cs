using System;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.Common;
using Kavita.Common.EnvironmentInfo;
using Kavita.Database;
using Kavita.Database.Extensions;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Kavita.Server.Extensions;
using Kavita.Server.Logging;
using Kavita.Server.ManualMigrations;
#if TELEMETRY
using Kavita.Server.Telemetry;
#endif
using Kavita.Services;
using Kavita.Services.SignalR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetVips;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Display;
using Serilog.Sinks.AspNetCore.SignalR.Extensions;
using Log = Serilog.Log;

namespace Kavita.Server;

public class Program
{
    private static readonly int HttpPort = Configuration.Port;

    protected Program()
    {
    }

    public static async Task Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Log.Logger = new LoggerConfiguration()
            .WriteTo.Console(new MessageTemplateTextFormatter(LogLevelOptions.OutputTemplate))
            .MinimumLevel
            .Information()
            .CreateBootstrapLogger();

        var directoryService = new DirectoryService(null!, new FileSystem());


        // Check if this is the first time running and if so, rename appsettings-init.json to appsettings.json
        HandleFirstRunConfiguration();


        // Before anything, check if JWT has been generated properly or if user still has default
        EnsureJwtTokenKey();

        try
        {
            var host = CreateHostBuilder(args).Build();

            using var scope = host.Services.CreateScope();
            var services = scope.ServiceProvider;
            var unitOfWork = services.GetRequiredService<IUnitOfWork>();

            InitNetVips();

#if TELEMETRY
            host.ReplaceFaroScripts();
#endif

            var migrationService = services.GetRequiredService<IMigrationService>();
            try
            {
                var logger = services.GetRequiredService<ILogger<Program>>();
                var context = services.GetRequiredService<DataContext>();

                await migrationService.CreateSnapshot();
                await migrationService.RunPreMigrations();

                var appLifetime = services.GetRequiredService<IHostApplicationLifetime>();
                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    appLifetime.ApplicationStopping,
                    timeoutCts.Token
                );

                try
                {
                    await context.Database.MigrateAsync(linkedCts.Token);
                }
                catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
                {
                    logger.LogCritical("Database migrations did not finish within 5 minutes");
                    throw;
                }
                catch (OperationCanceledException)
                {
                    logger.LogCritical("Database migration cancelled due to shutdown signal");
                    throw;
                }

                // Seed anything that should be there on setup
                await Seed.SeedRoles(services.GetRequiredService<RoleManager<AppRole>>());
                await Seed.SeedSettings(context, directoryService);
                await Seed.SeedThemes(context);
                await Seed.SeedFonts(context);
                await Seed.SeedDefaultStreams(unitOfWork);
                await Seed.SeedDefaultSideNavStreams(unitOfWork);
                await Seed.SeedMetadataSettings(context);
                await Seed.SeedDefaultHighlightSlots(unitOfWork);
                await Seed.SeedScrobbleProviders(context);

                await migrationService.RunPostMigrations();
                migrationService.DeleteSnapshot();
            }
            catch (Exception ex)
            {
                await migrationService.RestoreDatabase(ex);
                Environment.ExitCode = 1;
                return;
            }

            services.GetRequiredService<ILogger<Program>>().LogInformation("Database journal mode is {JournalMode}",
                await services.GetRequiredService<DataContext>().Database.GetJournalModeAsync());

            // Update the logger with the log level
            var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync();
            LogLevelOptions.SwitchLogLevel(settings.LoggingLevel);

            await host.RunAsync();
        } catch (Exception ex)
        {
            Log.Fatal(ex, "Host terminated unexpectedly");
        } finally
        {
            await Log.CloseAndFlushAsync();
        }
    }

    private static void EnsureJwtTokenKey()
    {
        if (Configuration.CheckIfJwtTokenSet() || Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == Environments.Development) return;

        Log.Logger.Information("Generating JWT TokenKey for encrypting user sessions...");
        var rBytes = new byte[256];
        RandomNumberGenerator.Create().GetBytes(rBytes);
        Configuration.JwtToken = Convert.ToBase64String(rBytes).Replace("/", string.Empty);
    }

    private static void HandleFirstRunConfiguration()
    {
        var firstRunConfigFilePath = Path.Join(Directory.GetCurrentDirectory(), "appsettings-init.json");
        var actualRunConfigFilePath = Path.Join(Directory.GetCurrentDirectory(), "config/appsettings.json");
        if (File.Exists(firstRunConfigFilePath) && !File.Exists(actualRunConfigFilePath))
        {
            File.Move(firstRunConfigFilePath, actualRunConfigFilePath);
        }
    }

    private static IHostBuilder CreateHostBuilder(string[] args) =>
        Host.CreateDefaultBuilder(args)
            .UseSerilog((ctx, _, configuration) =>
            {
                LogLevelOptions.CreateConfig(ctx, configuration);
            })
            .ConfigureAppConfiguration((hostingContext, config) =>
            {
                config.Sources.Clear();

                var env = hostingContext.HostingEnvironment;

                config.AddJsonFile("config/appsettings.json", optional: true, reloadOnChange: false)
                    .AddJsonFile($"config/appsettings.{env.EnvironmentName}.json",
                        optional: true, reloadOnChange: false);

                if (env.IsDevelopment())
                {
                    config.AddJsonFile("config/appsettings.Local.json", optional: true, reloadOnChange: false);
                }
            })
            .ConfigureWebHostDefaults(webBuilder =>
            {
                webBuilder.UseKestrel((ctx, opts) =>
                {
                    opts.ListenAnyOrIpAddresses(HttpPort, lo => lo.Protocols = HttpProtocols.Http1AndHttp2);
                    opts.ConfigureKavitaMetrics(ctx.Configuration);
                });

                webBuilder.UseStartup<Startup>();
            });

    /// <summary>
    /// Ensure NetVips does not cache
    /// </summary>
    /// <remarks>https://github.com/kleisauke/net-vips/issues/6#issuecomment-394379299</remarks>
    private static void InitNetVips()
    {
        Cache.MaxFiles = 0;
        NetVips.NetVips.BlockUntrusted = true;
    }
}
