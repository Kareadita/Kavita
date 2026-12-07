using System;
using Kavita.Models.DTOs.KavitaPlus.OAuth;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Extensions;

public static class ScrobbleProviderExtensions
{

    extension(ScrobbleProvider scrobbleProvider)
    {
        public OAuthUpstream? ToOAuthUpstream() => scrobbleProvider switch
        {
            ScrobbleProvider.Kavita => null,
            ScrobbleProvider.AniList => OAuthUpstream.AniList,
            ScrobbleProvider.Mal => OAuthUpstream.MyAnimeList,
            ScrobbleProvider.Cbr => null,
            ScrobbleProvider.Hardcover => OAuthUpstream.Hardcover,
            ScrobbleProvider.MangaBaka => OAuthUpstream.MangaBaka,
            _ => throw new ArgumentOutOfRangeException(nameof(scrobbleProvider), scrobbleProvider, null)
        };

        public bool SupportsOAuthTokenRefresh() => scrobbleProvider switch
        {
            ScrobbleProvider.Mal or ScrobbleProvider.MangaBaka or ScrobbleProvider.Hardcover => true,
            _ => false
        };
    }

    extension(AppUserScrobbleProvider userProvider)
    {
        /// <summary>
        /// True when a token is present and not known to be expired
        /// </summary>
        public bool HasUsableToken()
        {
            if (string.IsNullOrEmpty(userProvider.AuthenticationToken)) return false;

            // We don't know anything, assume valid
            if (userProvider.ValidUntilUtc == DateTime.MinValue)
                return true;

            return userProvider.ValidUntilUtc > DateTime.UtcNow;
        }
    }
}
