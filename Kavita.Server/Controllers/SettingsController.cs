using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Hangfire;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Models;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Email;
using Kavita.Models.DTOs.KavitaPlus.Metadata;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.DTOs.Settings;
using Kavita.Models.Entities.Enums;
using Kavita.Server.Extensions;
using Kavita.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using TaskScheduler = Kavita.Services.TaskScheduler;

namespace Kavita.Server.Controllers;

public class SettingsController(
    ILogger<SettingsController> logger,
    IUnitOfWork unitOfWork,
    IMapper mapper,
    IEmailService emailService,
    ILocalizationService localizationService,
    ISettingsService settingsService,
    IAuthenticationSchemeProvider authenticationSchemeProvider,
    IOidcService oidcService,
    IKepubifyConverterService kepubifyConverterService)
    : BaseApiController
{
    /// <summary>
    /// Returns the base url for this instance (if set)
    /// </summary>
    /// <returns></returns>
    [HttpGet("base-url")]
    public async Task<ActionResult<string>> GetBaseUrl()
    {
        var ct = HttpContext.RequestAborted;
        var settingsDto = await unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct);
        return Ok(settingsDto.BaseUrl);
    }

    /// <summary>
    /// Returns the Host name if set, empty string if not
    /// </summary>
    /// <returns></returns>
    [Authorize]
    [HttpGet("hostname")]
    public async Task<ActionResult<string>> GetServerHostName()
    {
        var ct = HttpContext.RequestAborted;
        var settingsDto = await unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct);
        return Ok(settingsDto.HostName);
    }

    /// <summary>
    /// Returns the server settings
    /// </summary>
    /// <returns></returns>
    [HttpGet]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<ServerSettingDto>> GetSettings()
    {
        var ct = HttpContext.RequestAborted;
        var settingsDto = await unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct);

        // Do not send OIDC secret to user
        settingsDto.OidcConfig.Secret = "*".Repeat(settingsDto.OidcConfig.Secret.Length);
        return Ok(settingsDto);
    }

    [HttpPost("reset")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<ServerSettingDto>> ResetSettings()
    {

        logger.LogInformation("{UserName} is resetting Server Settings", Username!);

        return await UpdateSettings(mapper.Map<ServerSettingDto>(Defaults.DefaultSettings));
    }

    /// <summary>
    /// Resets the IP Addresses
    /// </summary>
    /// <returns></returns>
    [HttpPost("reset-ip-addresses")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<ServerSettingDto>> ResetIpAddressesSettings()
    {
        var ct = HttpContext.RequestAborted;
        logger.LogInformation("{UserName} is resetting IP Addresses Setting", Username!);
        var ipAddresses = await unitOfWork.SettingsRepository.GetSettingAsync(ServerSettingKey.IpAddresses, ct);
        ipAddresses.Value = Configuration.DefaultIpAddresses;
        unitOfWork.SettingsRepository.Update(ipAddresses);

        if (!await unitOfWork.CommitAsync(ct))
        {
            await unitOfWork.RollbackAsync(ct);
        }

        return Ok(await unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct));
    }

    /// <summary>
    /// Resets the Base url
    /// </summary>
    /// <returns></returns>
    [HttpPost("reset-base-url")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<ServerSettingDto>> ResetBaseUrlSettings()
    {
        var ct = HttpContext.RequestAborted;
        logger.LogInformation("{UserName} is resetting Base Url Setting", Username!);
        var baseUrl = await unitOfWork.SettingsRepository.GetSettingAsync(ServerSettingKey.BaseUrl, ct);
        baseUrl.Value = Configuration.DefaultBaseUrl;
        unitOfWork.SettingsRepository.Update(baseUrl);

        if (!await unitOfWork.CommitAsync(ct))
        {
            await unitOfWork.RollbackAsync(ct);
        }

        Configuration.BaseUrl = baseUrl.Value;
        return Ok(await unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct));
    }

    /// <summary>
    /// Is the minimum information setup for Email to work
    /// </summary>
    /// <param name="forDevice">Device send-to doesn't need full email setup (hostname)</param>
    /// <returns></returns>
    [HttpGet("is-email-setup")]
    public async Task<ActionResult<bool>> IsEmailSetup(bool forDevice = false)
    {
        var ct = HttpContext.RequestAborted;
        var settings = await unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct);
        if (forDevice)
        {
            return Ok(settings.IsEmailSetupForSendToDevice());
        }

        return Ok(settings.IsEmailSetup());
    }


    /// <summary>
    /// Update Server settings
    /// </summary>
    /// <param name="updateSettingsDto"></param>
    /// <returns></returns>
    [HttpPost]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<ServerSettingDto>> UpdateSettings(ServerSettingDto updateSettingsDto)
    {
        var ct = HttpContext.RequestAborted;
        logger.LogInformation("{UserName} is updating Server Settings", Username!);

        try
        {
            var d = await settingsService.UpdateSettings(updateSettingsDto, ct);
            return Ok(d);
        }
        catch (KavitaException ex)
        {
            return BadRequest(await localizationService.TranslateAsync(UserId, ex.Message));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "There was an exception when updating server settings");
            return BadRequest(await localizationService.TranslateAsync(UserId, "generic-error"));
        }
    }

    /// <summary>
    /// All values allowed for Task Scheduling APIs. A custom cron job is not included. Disabled is not applicable for Cleanup.
    /// </summary>
    /// <returns></returns>
    [HttpGet("task-frequencies")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public ActionResult<IEnumerable<string>> GetTaskFrequencies()
    {
        return Ok(CronConverter.Options);
    }

    [HttpGet("library-types")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public ActionResult<IEnumerable<string>> GetLibraryTypes()
    {
        return Ok(Enum.GetValues<LibraryType>().Select(t => t.ToDescription()));
    }

    [HttpGet("log-levels")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public ActionResult<IEnumerable<string>> GetLogLevels()
    {
        return Ok(new[] {"Trace", "Debug", "Information", "Warning", "Critical"});
    }

    [HttpGet("opds-enabled")]
    public async Task<ActionResult<bool>> GetOpdsEnabled()
    {
        var ct = HttpContext.RequestAborted;
        var setting = await unitOfWork.SettingsRepository.GetSettingAsync(ServerSettingKey.EnableOpds, ct);
        return Ok(bool.Parse(setting.Value));
    }

    [HttpGet("kobo-enabled")]
    public async Task<ActionResult<bool>> GetKoboEnabled()
    {
        var ct = HttpContext.RequestAborted;
        var setting = await unitOfWork.SettingsRepository.GetSettingAsync(ServerSettingKey.EnableKobo, ct);
        return Ok(bool.Parse(setting.Value));
    }

    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpGet("kepubify-supported")]
    public ActionResult<KepubifyStatusDto> GetKepubifySupported()
    {
        return Ok(kepubifyConverterService.Status);
    }

    /// <summary>
    /// Saves EnableKepubify and queues the check. Returns Checking, the result comes as a kepubify-checked event
    /// </summary>
    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpPost("kepubify")]
    public async Task<ActionResult<KepubifyStatusDto>> UpdateKepubify(UpdateKepubifyDto dto)
    {
        var ct = HttpContext.RequestAborted;
        await unitOfWork.SettingsRepository.UpdateSettingAsync(ServerSettingKey.EnableKepubify, dto.Enabled.ToString(), ct);

        return Ok(kepubifyConverterService.QueueCheck());
    }

    /// <summary>
    /// The image steps a new Kobo starts with, and whether image processing is turned off for every Kobo
    /// </summary>
    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpGet("kobo-defaults")]
    public async Task<ActionResult<KoboServerDefaultsDto>> GetKoboDefaults()
    {
        return Ok(await unitOfWork.SettingsRepository.GetKoboServerDefaultsAsync(HttpContext.RequestAborted));
    }

    /// <summary>
    /// Saves the defaults. Only Kobos syncing for the first time take the image steps; existing profiles keep theirs
    /// </summary>
    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpPost("kobo-defaults")]
    public async Task<ActionResult<KoboServerDefaultsDto>> UpdateKoboDefaults(KoboServerDefaultsDto dto)
    {
        dto.ImageSteps.BlackLevel = dto.ImageSteps.AutoContrast && dto.ImageSteps.BlackLevel;
        await unitOfWork.SettingsRepository.UpdateSettingAsync(ServerSettingKey.DefaultKoboOptimizations,
            JsonSerializer.Serialize(dto), HttpContext.RequestAborted);

        return Ok(dto);
    }

    /// <summary>
    /// Whether Kobo downloads run the image steps. False when an admin turned image processing off
    /// </summary>
    [HttpGet("kobo-image-processing")]
    public async Task<ActionResult<bool>> GetKoboImageProcessing()
    {
        var defaults = await unitOfWork.SettingsRepository.GetKoboServerDefaultsAsync(HttpContext.RequestAborted);
        return Ok(!defaults.DisableImageProcessing);
    }

    /// <summary>
    /// Is the cron expression valid for Kavita's scheduler
    /// </summary>
    /// <param name="cronExpression"></param>
    /// <returns></returns>
    [HttpGet("is-valid-cron")]
    public ActionResult<bool> IsValidCron(string cronExpression)
    {
        // NOTE: This must match Hangfire's underlying cron system. Hangfire is unique
        return Ok(CronHelper.IsValidCron(cronExpression));
    }

    /// <summary>
    /// Sends a test email to see if email settings are hooked up correctly
    /// </summary>
    /// <returns></returns>
    [HttpPost("test-email-url")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<EmailTestResultDto>> TestEmailServiceUrl()
    {
        var ct = HttpContext.RequestAborted;
        var user = await unitOfWork.UserRepository.GetUserByIdAsync(UserId, ct: ct);
        if (string.IsNullOrEmpty(user?.Email)) return BadRequest("Your account has no email on record. Cannot email.");
        return Ok(await emailService.SendTestEmail(user!.Email));
    }

    /// <summary>
    /// Get the metadata settings for Kavita+ users.
    /// </summary>
    /// <returns></returns>
    [HttpGet("metadata-settings")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<MetadataSettingsDto>> GetMetadataSettings()
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await unitOfWork.SettingsRepository.GetMetadataSettingDto(ct));

    }

    /// <summary>
    /// Update the metadata settings for Kavita+ Metadata feature
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    [HttpPost("metadata-settings")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<MetadataSettingsDto>> UpdateMetadataSettings(MetadataSettingsDto dto)
    {
        var ct = HttpContext.RequestAborted;
        try
        {
            return Ok(await settingsService.UpdateMetadataSettings(dto, ct));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "There was an issue when updating metadata settings");
            return BadRequest(ex.Message);
        }
    }

    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpPost("run-metadata-mappings")]
    public async Task<ActionResult> RunMetadataMappings([FromBody] RunMetadataMappingsRequestDto requestDto)
    {
        var ct = HttpContext.RequestAborted;
        if (!requestDto.AllLibraries && requestDto.IncludedLibraries.Count == 0)
        {
            return BadRequest(await localizationService.TranslateAsync("mappings-re-run-no-libraries-selected"));
        }

        if (requestDto.ExcludedLibraries.Intersect(requestDto.IncludedLibraries).Any())
        {
            return BadRequest(await localizationService.TranslateAsync("mappings-re-run-libraries-overlap"));
        }

        if (TaskScheduler.IsMethodRunningOrEnqueued(nameof(IMetadataService.RunMetadataMappings), TaskSchedulerConstants.ScanQueue))
        {
            return BadRequest(await localizationService.TranslateAsync("mappings-re-run-in-progress"));
        }

        BackgroundJob.Enqueue<IMetadataService>(s => s.RunMetadataMappings(requestDto, CancellationToken.None));

        return Ok();
    }

    /// <summary>
    /// Import field mappings
    /// </summary>
    /// <returns></returns>
    [HttpPost("import-field-mappings")]
    [Authorize(Policy = PolicyGroups.AdminPolicy)]
    public async Task<ActionResult<FieldMappingsImportResultDto>> ImportFieldMappings([FromBody] ImportFieldMappingsDto dto)
    {
        var ct = HttpContext.RequestAborted;
        try
        {
            return Ok(await settingsService.ImportFieldMappings(dto.Data, dto.Settings, ct));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "There was an issue importing field mappings");
            return BadRequest(ex.Message);
        }
    }


    /// <summary>
    /// Retrieve publicly required configuration regarding Oidc
    /// </summary>
    /// <returns></returns>
    [AllowAnonymous]
    [HttpGet("oidc")]
    public async Task<ActionResult<OidcPublicConfigDto>> GetOidcConfig()
    {
        var ct = HttpContext.RequestAborted;
        var oidcScheme = await authenticationSchemeProvider.GetSchemeAsync(IdentityServiceExtensions.OpenIdConnect);

        var settings = (await unitOfWork.SettingsRepository.GetSettingsDtoAsync(ct)).OidcConfig;
        var publicConfig = mapper.Map<OidcPublicConfigDto>(settings);
        publicConfig.Enabled = oidcScheme != null &&
                               !string.IsNullOrEmpty(settings.Authority) &&
                               !string.IsNullOrEmpty(settings.ClientId) &&
                               !string.IsNullOrEmpty(settings.Secret);

        return Ok(publicConfig);
    }

    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpPost("reset-external-ids")]
    public async Task<IActionResult> ResetExternalIds()
    {
        var ct = HttpContext.RequestAborted;
        await oidcService.ClearOidcIds(ct);

        return Ok();
    }

    /// <summary>
    /// Validate if the given authority is reachable from the server
    /// </summary>
    /// <param name="authority"></param>
    /// <returns></returns>
    [Authorize(PolicyGroups.AdminPolicy)]
    [HttpPost("is-valid-authority")]
    public async Task<ActionResult<AuthorityValidationResult>> IsValidAuthority([FromBody] AuthorityValidationDto authority)
    {
        var ct = HttpContext.RequestAborted;
        return Ok(await settingsService.IsValidAuthority(authority.Authority, ct));
    }


}
