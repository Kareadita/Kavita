using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Kavita.API.Attributes;
using Kavita.Common;
using Kavita.Common.EnvironmentInfo;
using Kavita.Server.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Kavita.Server.Telemetry;

[SkipDeviceTracking]
public class TelemetryController(FaroForwarder faroForwarder): BaseApiController
{
    private const string FaroScriptResource = "Kavita.Server.Telemetry.Assets.faro-init.js";
    private const int FaroScriptCacheSeconds = 7 * 24 * 60 * 60; // One week

    [HttpPost("collect")]
    [RequestSizeLimit(512 * 1024)]
    public async Task<ActionResult> CollectUiMetrics()
    {
        var ms = new MemoryStream();
        await Request.Body.CopyToAsync(ms, HttpContext.RequestAborted);

        faroForwarder.TryEnqueue(ms.ToArray());
        return Ok();
    }

    [AllowAnonymous]
    [HttpGet("faro.js")]
    public async Task<ActionResult> GetFaroScript()
    {
        await using var rsc = typeof(TelemetryController).Assembly.GetManifestResourceStream(FaroScriptResource);
        if (rsc is null) return NotFound();

        using var reader = new StreamReader(rsc);
        var script = await reader.ReadToEndAsync(HttpContext.RequestAborted);

        var config = JsonSerializer.Serialize(new
        {
            version = BuildInfo.Version.ToString(),
            baseUrl = Configuration.BaseUrl.TrimEnd('/'),
            sampleRate = 1.0
        });
        script = script.Replace("__CONFIG__", config);

        return CachedContent(Encoding.UTF8.GetBytes(script), "text/javascript; charset=utf-8", maxAge: FaroScriptCacheSeconds);
    }
}
