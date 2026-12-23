using AlephMapper;
using Kavita.Models.DTOs.Device.EmailDevice;
using Kavita.Models.DTOs.Email;
using Kavita.Models.DTOs.Progress;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Mappers;

public static partial class DeviceMapper
{
    [Projectable]
    public static EmailDeviceDto ToEmailDeviceDto(Device source) => new()
    {
        Id = source.Id,
        EmailAddress = source.EmailAddress,
        Name = source.Name,
        Platform = source.Platform
    };

    [Projectable]
    public static EmailHistoryDto ToEmailHistoryDto(EmailHistory source) => new()
    {
        Id = source.Id,
        EmailTemplate = source.EmailTemplate,
        ErrorMessage = source.ErrorMessage,
        SendDate = source.SendDate,
        Sent = source.Sent,
        ToUserName = source.AppUser.UserName
    };

    internal static ClientInfoDto ToClientInfoDto(this ClientInfoData source) => new()
    {
        AppVersion = source.AppVersion,
        AuthType = source.AuthType,
        Browser = source.Browser,
        BrowserVersion = source.BrowserVersion,
        ClientType = source.ClientType,
        DeviceType = source.DeviceType,
        IpAddress = source.IpAddress,
        Orientation = source.Orientation,
        Platform = source.Platform,
        ScreenHeight = source.ScreenHeight,
        ScreenWidth = source.ScreenWidth,
        UserAgent = source.UserAgent
    };

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static ClientDeviceDto ToClientDeviceDto(ClientDevice source) => new()
    {
        Id = source.Id,
        CurrentClientInfo = source.CurrentClientInfo?.ToClientInfoDto(),
        FirstSeenUtc = source.FirstSeenUtc,
        FriendlyName = source.FriendlyName,
        LastSeenUtc = source.LastSeenUtc,
        OwnerUserId = source.AppUserId,
        OwnerUsername = source.AppUser.UserName,
        UiFingerprint = source.UiFingerprint,
    };
}
