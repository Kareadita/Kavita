using System;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Kavita.Models.Constants;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Kobo;
using Kavita.Server.Store;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.Middleware;

/// <summary>
/// Middleware that resolves user identity from various authentication methods
/// (JWT, Auth Key, OIDC) and provides a unified IUserContext for downstream components.
/// Must run after UseAuthentication() and UseAuthorization().
/// </summary>
public class UserContextMiddleware(RequestDelegate next, ILogger<UserContextMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, UserContext userContext)
    {
        try
        {
            userContext.Clear();

            if (context.User.Identity?.IsAuthenticated == true)
            {
                var userId = TryGetUserIdFromClaim(context.User, ClaimTypes.NameIdentifier);

                var username = context.User.FindFirst(JwtRegisteredClaimNames.Name)?.Value;

                var roles = context.User.FindAll(ClaimTypes.Role)
                    .Select(c => c.Value)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (userId.HasValue && username != null)
                {
                    var authType = TryParseAuthTypeClaim(context.User) ?? AuthenticationType.Unknown;
                    var authKey = context.User.FindFirst("AuthKey")?.Value;

                    userContext.SetUserContext(userId.Value, username, authType, roles, authKey);
                }
            }

            var koboRequest = TryGetKoboRequest(context.Request.Headers);
            if (koboRequest != null)
            {
                userContext.SetKoboRequest(koboRequest);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error resolving user context");
            // Don't break the pipeline, let authorization handle it
        }

        await next(context);
    }

    private static AuthenticationType? TryParseAuthTypeClaim(ClaimsPrincipal user)
    {
        var authTypeClaim = user.FindFirst("AuthType")?.Value;
        return authTypeClaim != null && Enum.TryParse<AuthenticationType>(authTypeClaim, out var authType)
            ? authType
            : null;
    }

    private static KoboRequestHeaders? TryGetKoboRequest(IHeaderDictionary headers)
    {
        var deviceId = headers[KoboHeaders.KoboDeviceId].FirstOrDefault();
        if (string.IsNullOrEmpty(deviceId)) return null;

        return new KoboRequestHeaders(
            deviceId,
            headers[KoboHeaders.KoboDeviceModel].FirstOrDefault(),
            headers[KoboHeaders.KoboPlatformId].FirstOrDefault(),
            headers[KoboHeaders.KoboAppVersion].FirstOrDefault(),
            headers[KoboHeaders.KoboDeviceOs].FirstOrDefault(),
            headers[KoboHeaders.KoboDeviceOsVersion].FirstOrDefault(),
            headers[KoboHeaders.KoboAffiliateName].FirstOrDefault(),
            headers.UserAgent.FirstOrDefault());
    }

    private static int? TryGetUserIdFromClaim(ClaimsPrincipal claims, string claimType)
    {
        var claim = claims.FindFirst(claimType);
        if (claim != null && int.TryParse(claim.Value, out var userId))
        {
            return userId;
        }

        return null;
    }
}
