namespace MoonLauncher.Core.Accounts
{
    internal static class AccountUuid
    {
        // IGameSession.Uuid 契约是带横线小写十六进制；微软与外置接口返回 32 位无横线
        public static string Flat(string uuid)
        {
            return string.IsNullOrEmpty(uuid) ? uuid : uuid.Replace("-", string.Empty).ToLowerInvariant();
        }

        public static string Dashed(string uuid)
        {
            string flat = Flat(uuid);
            if (flat == null || flat.Length != 32)
            {
                return uuid;
            }

            return flat.Substring(0, 8) + "-" + flat.Substring(8, 4) + "-" + flat.Substring(12, 4) + "-"
                + flat.Substring(16, 4) + "-" + flat.Substring(20, 12);
        }
    }
}
