using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kavita.Server.Telemetry;

public sealed class FaroForwarder(IHttpClientFactory httpClientFactory, IOptions<TelemetryOptions> options, ILogger<FaroForwarder> logger) : BackgroundService
{
    public const string HttpClientName = "FaroForwarder";

    private const int QueueCapacity = 100;
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    private readonly Target[] _targets = options.Value.Targets
        .Where(alloy => alloy.FaroUrl is not null)
        .Select(alloy => new Target(alloy.FaroUrl!, Channel.CreateBounded<byte[]>(
            new BoundedChannelOptions(QueueCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
            })))
        .ToArray();

    public bool TryEnqueue(byte[] payload)
    {
        var queued = false;
        foreach (var target in _targets)
        {
            queued |= target.Queue.Writer.TryWrite(payload);
        }

        return queued;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return Task.WhenAll(_targets.Select(target => ForwardAsync(target, stoppingToken)));
    }

    private async Task ForwardAsync(Target target, CancellationToken stoppingToken)
    {
        await foreach (var payload in target.Queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await SendAsync(target.Url, payload, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogDebug(ex, "Failed to forward UI telemetry to {Url}", target.Url);
            }
        }
    }

    private async Task SendAsync(Uri url, byte[] payload, CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(SendTimeout);

        using var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using var client = httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.PostAsync(url, content, timeout.Token);
        response.EnsureSuccessStatusCode();
    }

    private sealed record Target(Uri Url, Channel<byte[]> Queue);
}
