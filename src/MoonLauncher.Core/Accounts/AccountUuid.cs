namespace MoonLauncher.Core.Accounts
{
    internal static class AccountUuid
    {
        public static bool IsValid(string uuid)
        {
            string flat = Flat(uuid);
            if (flat == null || flat.Length != 32)
            {
                return false;
            }

            for (int i = 0; i < flat.Length; i++)
            {
                char c = flat[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }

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
