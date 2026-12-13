using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class AccountsLocalizationTests
    {
        private static readonly string[] Keys =
        {
            "accounts.microsoft.clientIdMissing",
            "accounts.microsoft.clientIdRejected",
            "accounts.microsoft.waitingUser",
            "accounts.microsoft.stageXbox",
            "accounts.microsoft.stageXsts",
            "accounts.microsoft.stageMinecraft",
            "accounts.microsoft.expired",
            "accounts.microsoft.declined",
            "accounts.microsoft.relogin",
            "accounts.microsoft.badResponse",
            "accounts.microsoft.notOwned",
            "accounts.microsoft.noXboxProfile",
            "accounts.microsoft.regionUnavailable",
            "accounts.microsoft.adultVerification",
            "accounts.microsoft.childAccount",
            "accounts.microsoft.xstsRejected",
            "accounts.microsoft.requestFailed",
            "accounts.microsoft.sslCertificateError",
            "accounts.microsoft.proxyConnectionError",
            "accounts.microsoft.timeoutError",
            "accounts.microsoft.sslHandshakeError",
            "accounts.yggdrasil.emptyInput",
            "accounts.yggdrasil.noProfile",
            "accounts.yggdrasil.loginFailed",
            "accounts.yggdrasil.loginFailedUnexpected",
            "accounts.yggdrasil.relogin",
            "accounts.yggdrasil.httpsRequired",
            "accounts.offline.invalidName",
            "accounts.store.saveFailed",
            "accounts.store.loadFailed",
            "accounts.store.backupNotice",
        };

        private readonly Localizer _localizer = new Localizer();

        [Theory]
        [InlineData("zh-CN")]
        [InlineData("en-US")]
        public void EveryAccountKeyExistsInBothCultures(string culture)
        {
            foreach (string key in Keys)
            {
                Assert.False(string.IsNullOrEmpty(_localizer.Get(culture, key)), key + " missing in " + culture);
            }
        }
    }
}
