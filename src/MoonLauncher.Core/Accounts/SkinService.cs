using System;
using System.Globalization;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Accounts
{
    public static class SkinService
    {
        public const string Steve = "steve";
        public const string Alex = "alex";

        public static string GetDefaultSkin(IAccount account)
        {
            var offline = account as OfflineAccount;
            if (offline != null && string.Equals(offline.Skin, Steve, StringComparison.OrdinalIgnoreCase))
            {
                return Steve;
            }

            if (offline != null && string.Equals(offline.Skin, Alex, StringComparison.OrdinalIgnoreCase))
            {
                return Alex;
            }

            return IsAlexUuid(GetUuid(account)) ? Alex : Steve;
        }

        public static string GetSkinSiteUrl(YggdrasilAccount account)
        {
            if (account == null || string.IsNullOrEmpty(account.BaseUrl))
            {
                return null;
            }

            string url = account.BaseUrl.Trim().TrimEnd('/');
            const string apiSuffix = "/api/yggdrasil";
            if (url.EndsWith(apiSuffix, StringComparison.OrdinalIgnoreCase))
            {
                url = url.Substring(0, url.Length - apiSuffix.Length);
            }

            return url;
        }

        // 与 net.minecraft.world.entity.player.Player#getSkin 的 UUID.hashCode() 奇偶规则一致
        internal static bool IsAlexUuid(string uuid)
        {
            string flat = AccountUuid.Flat(uuid);
            ulong most;
            ulong least;
            if (flat == null || flat.Length != 32
                || !ulong.TryParse(flat.Substring(0, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out most)
                || !ulong.TryParse(flat.Substring(16, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out least))
            {
                return false;
            }

            long hilo = unchecked((long)(most ^ least));
            int hash = unchecked((int)(hilo >> 32)) ^ unchecked((int)hilo);
            return (hash & 1) != 0;
        }

        private static string GetUuid(IAccount account)
        {
            var offline = account as OfflineAccount;
            if (offline != null)
            {
                return new OfflineGameSession(offline.UserName).Uuid;
            }

            var microsoft = account as MicrosoftAccount;
            if (microsoft != null)
            {
                return microsoft.Uuid;
            }

            var yggdrasil = account as YggdrasilAccount;
            return yggdrasil == null ? null : yggdrasil.Uuid;
        }
    }
}
