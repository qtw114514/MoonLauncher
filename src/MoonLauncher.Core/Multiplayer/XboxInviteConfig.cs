using System;
using System.Globalization;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class XboxInviteConfig
    {
        public const string ScidSettingKey = "multiplayer.xbox.scid";
        public const string TemplateNameSettingKey = "multiplayer.xbox.templateName";
        public const string TitleIdSettingKey = "multiplayer.xbox.titleId";

        public string Scid { get; set; }

        public string TemplateName { get; set; }

        public uint TitleId { get; set; }

        public bool IsValid
        {
            get
            {
                Guid guid;
                return Guid.TryParse(Scid, out guid) &&
                    IsSegment(TemplateName) &&
                    TitleId != 0;
            }
        }

        public static XboxInviteConfig Load(CoreSettings settings)
        {
            var config = new XboxInviteConfig();
            if (settings == null)
            {
                return config;
            }

            config.Scid = (settings.GetString(ScidSettingKey, string.Empty) ?? string.Empty).Trim();
            config.TemplateName = (settings.GetString(TemplateNameSettingKey, string.Empty) ?? string.Empty).Trim();
            config.TitleId = ReadTitleId(settings);
            return config;
        }

        private static uint ReadTitleId(CoreSettings settings)
        {
            string text = settings.GetString(TitleIdSettingKey, null);
            uint parsed;
            if (!string.IsNullOrWhiteSpace(text) && uint.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }

            int number = settings.GetInt(TitleIdSettingKey, 0);
            return number > 0 ? (uint)number : 0;
        }

        private static bool IsSegment(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64)
            {
                return false;
            }

            foreach (char c in value)
            {
                if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
                {
                    return false;
                }
            }

            return true;
        }
    }
}
