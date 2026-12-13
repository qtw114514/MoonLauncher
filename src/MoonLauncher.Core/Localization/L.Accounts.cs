namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class Accounts
        {
            public static class Microsoft
            {
                public static string ClientIdMissing
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.clientIdMissing"); }
                }

                public static string ClientIdRejected
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.clientIdRejected"); }
                }

                public static string WaitingUser
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.waitingUser"); }
                }

                public static string StageXbox
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.stageXbox"); }
                }

                public static string StageXsts
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.stageXsts"); }
                }

                public static string StageMinecraft
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.stageMinecraft"); }
                }

                public static string Expired
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.expired"); }
                }

                public static string Declined
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.declined"); }
                }

                public static string Relogin
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.relogin"); }
                }

                public static string BadResponse
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.badResponse"); }
                }

                public static string NotOwned
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.notOwned"); }
                }

                public static string NoXboxProfile
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.noXboxProfile"); }
                }

                public static string RegionUnavailable
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.regionUnavailable"); }
                }

                public static string AdultVerification
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.adultVerification"); }
                }

                public static string ChildAccount
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.childAccount"); }
                }

                public static string XstsRejected
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.xstsRejected"); }
                }

                public static string RequestFailed
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.requestFailed"); }
                }

                public static string SslCertificateError
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.sslCertificateError"); }
                }

                public static string ProxyConnectionError
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.proxyConnectionError"); }
                }

                public static string TimeoutError
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.timeoutError"); }
                }

                public static string SslHandshakeError
                {
                    get { return Localizer.Get(_culture, "accounts.microsoft.sslHandshakeError"); }
                }
            }

            public static class Yggdrasil
            {
                public static string EmptyInput
                {
                    get { return Localizer.Get(_culture, "accounts.yggdrasil.emptyInput"); }
                }

                public static string NoProfile
                {
                    get { return Localizer.Get(_culture, "accounts.yggdrasil.noProfile"); }
                }

                public static string LoginFailed
                {
                    get { return Localizer.Get(_culture, "accounts.yggdrasil.loginFailed"); }
                }

                public static string LoginFailedUnexpected
                {
                    get { return Localizer.Get(_culture, "accounts.yggdrasil.loginFailedUnexpected"); }
                }

                public static string Relogin
                {
                    get { return Localizer.Get(_culture, "accounts.yggdrasil.relogin"); }
                }

                public static string HttpsRequired
                {
                    get { return Localizer.Get(_culture, "accounts.yggdrasil.httpsRequired"); }
                }

                public static string AuthlibFailed
                {
                    get { return Localizer.Get(_culture, "accounts.yggdrasil.authlibFailed"); }
                }
            }

            public static class Offline
            {
                public static string InvalidName
                {
                    get { return Localizer.Get(_culture, "accounts.offline.invalidName"); }
                }
            }

            public static class Store
            {
                public static string SaveFailed
                {
                    get { return Localizer.Get(_culture, "accounts.store.saveFailed"); }
                }

                public static string LoadFailed
                {
                    get { return Localizer.Get(_culture, "accounts.store.loadFailed"); }
                }

                public static string BackupNotice
                {
                    get { return Localizer.Get(_culture, "accounts.store.backupNotice"); }
                }
            }
        }
    }
}
