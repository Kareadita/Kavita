using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Services.Helpers.Kobo;
using Microsoft.AspNetCore.Http;
#if DEBUG
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
#endif

namespace Kavita.Services.Extensions;

public static class KoboProxyExtensions
{
    public static void CopyRequest(this HttpRequestMessage message, HttpRequest request, Func<string, bool> copyHeader, object? body = null)
    {
        foreach (var header in request.Headers)
        {
            if (copyHeader(header.Key))
            {
                message.Headers.TryAddWithoutValidation(header.Key, [.. header.Value]);
            }
        }

        if (body != null)
        {
            message.Content = JsonContent.Create(body, options: KoboJsonOptions.JsonSerializerOptions);
        }
        else if (request.ContentLength > 0 || request.Headers.ContainsKey("Transfer-Encoding"))
        {
            var content = new StreamContent(request.Body);
            foreach (var h in request.Headers.Where(h =>
                         h.Key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase)))
            {
                content.Headers.TryAddWithoutValidation(h.Key, [.. h.Value]);
            }

            message.Content = content;
        }
    }

    public static async Task CopyResponse(this HttpResponse response, HttpResponseMessage message, Func<string, bool> copyHeader, CancellationToken cancellationToken)
    {
        response.StatusCode = (int)message.StatusCode;

        foreach (var header in message.Headers)
        {
            if (copyHeader(header.Key))
            {
                response.Headers[header.Key] = header.Value.ToArray();
            }
        }

        foreach (var header in message.Content.Headers)
        {
            response.Headers[header.Key] = header.Value.ToArray();
        }

        // Kestrel will do this for us
        response.Headers.Remove("transfer-encoding");

        await message.Content.CopyToAsync(response.Body, cancellationToken);
    }

#if DEBUG
    private static readonly bool ProxyDebugEnabled = Environment.GetEnvironmentVariable("KAVITA_KOBO_PROXY_DEBUG") == "true";

    public static async Task LogProxyRequest(this ILogger logger, HttpRequestMessage message, CancellationToken cancellationToken)
    {
        if (!ProxyDebugEnabled) return;

        var body = await ReadBodyForLog(message.Content, cancellationToken);
        logger.LogInformation("[Kobo Proxy] Request {Method} {Url}\nHeaders:\n{Headers}\nBody:\n{Body}",
            message.Method, message.RequestUri, FormatHeaders(message.Headers, message.Content), body);
    }

    public static async Task LogProxyResponse(this ILogger logger, HttpResponseMessage message, CancellationToken cancellationToken)
    {
        if (!ProxyDebugEnabled) return;

        var body = await ReadBodyForLog(message.Content, cancellationToken);
        logger.LogInformation("[Kobo Proxy] Response {StatusCode} for {Url}\nHeaders:\n{Headers}\nBody:\n{Body}",
            (int)message.StatusCode, message.RequestMessage?.RequestUri, FormatHeaders(message.Headers, message.Content), body);
    }

    private static string FormatHeaders(HttpHeaders headers, HttpContent? content)
    {
        var sb = new StringBuilder();
        var all = content == null ? headers : headers.Concat(content.Headers);
        foreach (var header in all)
        {
            sb.Append("  ").Append(header.Key).Append(": ").AppendJoin(", ", header.Value).AppendLine();
        }

        return sb.ToString();
    }

    private static async Task<string> ReadBodyForLog(HttpContent? content, CancellationToken cancellationToken)
    {
        if (content == null) return "<none>";

        // Buffer allows it to be reread later
        await content.LoadIntoBufferAsync(cancellationToken);

        if (content.Headers.ContentEncoding.Count > 0)
        {
            var bytes = await content.ReadAsByteArrayAsync(cancellationToken);
            return $"<{bytes.Length} bytes, {string.Join(", ", content.Headers.ContentEncoding)} encoded>";
        }

        return await content.ReadAsStringAsync(cancellationToken);
    }
#endif
}
