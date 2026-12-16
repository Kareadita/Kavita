using System;
using System.Net.Http;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Store;
using Kavita.Models.Entities.Enums;
using Kavita.Server.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace Kavita.Server.Controllers;

[KoboDeviceAuthenticate]
[ApiExplorerSettings(IgnoreApi = true)]
[ServerSettingEnabled(ServerSettingKey.EnableKobo, "kobo-sync-disabled")]
public class KoboFallbackController(IUnitOfWork unitOfWork, IKoboSyncService koboSyncService, IUserContext userContext, IHttpClientFactory httpClientFactory): ControllerBase
{

    /// <summary>
    /// Libby(?) endpoints from #5088 user observed only
    /// </summary>
    /// <returns></returns>
    [Route("api/v1/overdrive/{**catchall}")]
    public async Task<ActionResult> OverdriveFallback()
    {
        if (await ShouldForward())
        {
            await ProxyToReadingServices();
            return new EmptyResult();
        }

        return Ok();
    }

    /// <summary>
    /// This must return successfully on some devices to sync correctly (#5108)
    /// </summary>
    [HttpGet("api/UserStorage/Metadata")]
    public async Task<ActionResult> UserStorageMetadata()
    {
        if (await ShouldForward())
        {
            await ProxyToReadingServices();
            return new EmptyResult();
        }

        return Ok(new { continuationToken = (string?) null, metadata = Array.Empty<object>() });
    }

    /// <summary>
    /// Catches anything else in api/UserStorage/ just in case
    /// </summary>
    /// <returns></returns>
    [Route("api/UserStorage/{**catchAll}")]
    public async Task<ActionResult> UserStorageFallback()
    {
        if (await ShouldForward())
        {
            await ProxyToReadingServices();
            return new EmptyResult();
        }

        return Ok();
    }

    private Task ProxyToReadingServices()
    {
        return koboSyncService.ProxyRequest(null, HttpContext.RequestAborted,
            httpClient: httpClientFactory.CreateClient("KoboReadingServices"));
    }

    private async Task<bool> ShouldForward()
    {
        var koboSyncSettings = await unitOfWork.UserRepository
            .GetKoboSyncPreferences(userContext.GetUserIdOrThrow(), HttpContext.RequestAborted);
        return koboSyncSettings.ForwardToKoboStore;
    }
}
