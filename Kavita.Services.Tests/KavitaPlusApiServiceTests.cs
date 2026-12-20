using Flurl.Http.Testing;
using Kavita.API.Database;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.KavitaPlus.License;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Services.Plus;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Kavita.Services.Tests;

public class KavitaPlusApiServiceTests : IDisposable
{
    private readonly HttpTest _httpTest = new();
    private readonly KavitaPlusApiService _sut;

    public KavitaPlusApiServiceTests()
    {
        // Flurl throws when a client is registered after a request already created it, which breaks ScrobblingServiceTests
        FlurlConfiguration.ConfigureClientForUrl(Configuration.KavitaPlusApiUrl);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SettingsRepository.GetSettingAsync(ServerSettingKey.LicenseKey, Arg.Any<CancellationToken>())
            .Returns(new ServerSetting { Key = ServerSettingKey.LicenseKey, Value = "license" });

        _sut = new KavitaPlusApiService(Substitute.For<ILogger<KavitaPlusApiService>>(), unitOfWork,
            new EphemeralDataProtectionProvider());
    }

    public void Dispose()
    {
        _httpTest.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task RenewLicenseAsync_Blocked_KeepsTheErrorCode()
    {
        _httpTest.RespondWith("""{"isSuccess":false,"data":null,"errorMessage":"This account can't use Kavita+.","errorCode":5}""");

        var result = await _sut.RenewLicenseAsync(new RenewKavitaPlusLicenseDto(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(KavitaPlusRegistrationErrorCode.Blocked, result.ErrorCode);
    }
}
