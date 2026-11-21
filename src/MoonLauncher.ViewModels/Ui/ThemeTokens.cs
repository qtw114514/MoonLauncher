using System;
using System.Globalization;

namespace MoonLauncher.ViewModels.Ui
{
    public static class ThemeTokens
    {
        public const string ColorTransparent = "#00000000";
        public const string ColorBackground = "#FF08090D";
        public const string ColorBackgroundGlowPrimary = "#1B7A91FF";
        public const string ColorBackgroundGlowSecondary = "#0C7696FF";
        public const string ColorTopBarBackgroundStart = "#B80A0C12";
        public const string ColorTopBarBackgroundEnd = "#B808090D";
        public const string ColorTopBarBackgroundCompact = "#F008090D";
        public const string ColorSurface = "#09FFFFFF";
        public const string ColorCard = ColorSurface;
        public const string ColorControlHover = "#10FFFFFF";
        public const string ColorCardHover = ColorControlHover;
        public const string ColorElevated = "#16FFFFFF";
        public const string ColorDialog = "#F7141720";
        public const string ColorScrim = "#B308090D";
        public const string ColorBorder = "#17FFFFFF";
        public const string ColorControlBorder = ColorBorder;
        public const string ColorLine = "#0EFFFFFF";
        public const string ColorLineStrong = "#24FFFFFF";
        public const string ColorControlTrack = ColorControlBorder;
        public const string ColorTextPrimary = "#FFE9EDF6";
        public const string ColorTextSecondary = "#FFB7C0D4";
        public const string ColorTextTertiary = "#FF9AA4B8";
        public const string ColorTextDisabled = "#FFA8B2C6";
        public const string ColorOnAccent = "#FF0A0E1A";
        public const string ColorAccentForeground = ColorOnAccent;
        public const string ColorDanger = "#FFFF7075";
        public const string ColorSuccess = "#FF65C99A";
        public const string ColorWarning = "#FFE8B45F";
        public const string ColorSelection = "#4293A7FF";
        public const string ColorFocusHalo = "#1C93A7FF";
        public const string ColorInputFocusHalo = "#1A93A7FF";
        public const string ColorScrollBar = "#1CFFFFFF";
        public const string ColorScrollBarHover = "#2EFFFFFF";
        public const string ColorWindowShadow = "#99000000";
        public const string ColorPopupShadow = "#88000000";
        public const string ColorDrawerShadow = "#55000000";
        public const string ColorDockShadow = "#66000000";
        public const string ColorTopBarHighlight = "#07FFFFFF";
        public const string ColorAccentLineTransparent = "#0093A7FF";
        public const string ColorAccentLineSoft = "#2493A7FF";
        public const string ColorAccentLineStrong = "#3D93A7FF";
        public const string ColorBrandGlow = "#8093A7FF";
        public const string ColorVersionBadgeText = "#FF8E99B2";
        public const string ColorVersionBadgeBackground = "#0BFFFFFF";
        public const string ColorTabPillBorder = "#16FFFFFF";
        public const string ColorTabPillStart = "#20CBD6FF";
        public const string ColorTabPillEnd = "#0EB0C0FF";
        public const string ColorSearchBackground = "#08FFFFFF";
        public const string ColorKeyboardBackground = "#09FFFFFF";
        public const string ColorDangerHover = "#26FF7075";
        public const string ColorPrimaryBorder = "#24FFFFFF";
        public const string ColorPrimaryPressedText = "#FFFFFFFF";
        public const string ColorVersionBox = "#04FFFFFF";
        public const string ColorVersionRowHover = "#0AFFFFFF";
        public const string ColorVersionRowActiveBorder = "#5793A7FF";
        public const string ColorVersionBadgeBorder = "#16FFFFFF";
        public const string ColorVersionBadgeTextBright = "#FFF2F5FC";
        public const string ColorAvatarBackground = "#FF14171F";
        public const string ColorAccountStatus = "#FF6D7891";
        public const string ColorNewsRuleStart = "#7593A7FF";
        public const string ColorNewsRuleMiddle = "#2993A7FF";
        public const string ColorNewsRuleEnd = "#0093A7FF";
        public const string ColorNewsHeroStart = "#FF101728";
        public const string ColorNewsHeroMiddle = "#FF0B1120";
        public const string ColorNewsHeroEnd = "#FF080B13";
        public const string ColorNewsSkyStart = "#FF1B2850";
        public const string ColorNewsSkyEnd = "#FF6072A1";
        public const string ColorNewsShadeMiddle = "#4008090D";
        public const string ColorNewsShadeEnd = "#E008090D";
        public const string ColorNewsDescription = "#A8CED0E8";
        public const string ColorNewsButton = "#13FFFFFF";
        public const string ColorNewsButtonBorder = "#29FFFFFF";
        public const string ColorRoomPickHover = "#0EFFFFFF";
        public const string ColorRoomState = "#FF5A6478";
        public const string ColorRoomText = "#FFDBE1EE";
        public const string ColorConnectionLog = "#55000000";
        public const string ColorNetworkBar = "#E611141C";
        public const string ColorNetworkTabText = "#FFF4F6FC";
        public const string ColorPlaceholderBorder = "#3893A7FF";
        public const string ColorPlaceholderText = "#FF79839A";
        public const string ColorPlaceholderTag = "#FF7D88A4";
        public const string ColorLogBackground = "#FF05060A";
        public const string ColorMoonGradientStart = "#FFE2E9FF";
        public const string ColorMoonGradientMiddle = "#FFB3C2FF";
        public const string ColorMoonGradientEnd = "#FF8192F0";

        public const string AccentMoonlight = "#FF93A7FF";
        public const string AccentGrass = "#FF63B850";
        public const string AccentEnder = "#FF7C5CFA";
        public const string AccentLava = "#FFF08A24";
        public const string AccentSakura = "#FFE5568B";
        public const string AccentPrismarine = "#FF0EA5B7";
        public const string AccentRedstone = "#FFD9483B";
        public const string AccentObsidian = "#FF3C4454";

        public static readonly string[] AccentPresets =
        {
            AccentMoonlight,
            AccentGrass,
            AccentEnder,
            AccentLava,
            AccentSakura,
            AccentPrismarine,
            AccentRedstone,
            AccentObsidian
        };

        private static string _colorAccent = AccentMoonlight;
        private static string _colorAccentHover = "#FFAAB8FF";
        private static string _colorAccentPressed = "#FF6A79E6";
        private static string _colorAccentSoft = "#2493A7FF";
        private static string _colorAccentSoft2 = "#3893A7FF";

        public static string ColorAccent
        {
            get { return _colorAccent; }
        }

        public static string ColorAccentHover
        {
            get { return _colorAccentHover; }
        }

        public static string ColorAccentPressed
        {
            get { return _colorAccentPressed; }
        }

        public static string ColorAccentSoft
        {
            get { return _colorAccentSoft; }
        }

        public static string ColorAccentSoft2
        {
            get { return _colorAccentSoft2; }
        }

        public static event EventHandler ThemeChanged;

        public static bool IsValidAccent(string accent)
        {
            if (accent == null)
            {
                return false;
            }

            accent = accent.Trim();
            if (accent.Length != 7 || accent[0] != '#')
            {
                return false;
            }

            for (int i = 1; i < accent.Length; i++)
            {
                char c = accent[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                {
                    return false;
                }
            }

            return true;
        }

        public static void SetAccent(string accent)
        {
            if (!IsValidAccent(accent))
            {
                throw new ArgumentException("Accent must use #RRGGBB format.", "accent");
            }

            string normalized = accent.Trim().ToUpperInvariant();
            string opaque = "#FF" + normalized.Substring(1);
            if (string.Equals(_colorAccent, opaque, StringComparison.Ordinal))
            {
                return;
            }

            int red = ParseChannel(normalized.Substring(1, 2));
            int green = ParseChannel(normalized.Substring(3, 2));
            int blue = ParseChannel(normalized.Substring(5, 2));
            string rgb = normalized.Substring(1);

            _colorAccent = opaque;
            _colorAccentHover = "#E0" + rgb;
            _colorAccentPressed = "#FF" + ScaleChannel(red) + ScaleChannel(green) + ScaleChannel(blue);
            _colorAccentSoft = "#24" + rgb;
            _colorAccentSoft2 = "#38" + rgb;

            var handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        public static bool TrySetAccent(string accent)
        {
            if (!IsValidAccent(accent))
            {
                return false;
            }

            SetAccent(accent);
            return true;
        }

        private static int ParseChannel(string value)
        {
            return int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        private static string ScaleChannel(int value)
        {
            return ((int)Math.Floor(value * 0.78 + 0.5)).ToString("X2", CultureInfo.InvariantCulture);
        }

        public const double SizeTopBar = 60;
        public const double SizeWindowMargin = 14;
        public const double SizeWindowBorder = 1;
        public const double SizeControl = 36;
        public const double SizeControlSmall = 34;
        public const double SizePrimaryButton = 44;
        public const double SizeIconButton = 36;
        public const double SizeIcon = 18;
        public const double SizeButtonIcon = 14;
        public const double SizeDockIcon = 16;
        public const double SizeSearchIcon = 14;
        public const double SizeSearchWidth = 248;
        public const double SizeSearchFocusWidth = 306;
        public const double SizeSearchHeight = 34;
        public const double SizeTabWidth = 64;
        public const double SizeTabHeight = 30;
        public const double SizeSwitchWidth = 40;
        public const double SizeSwitchHeight = 22;
        public const double SizeSwitchThumb = 16;
        public const double SizeSwitchTravel = 18;
        public const double SizeProgress = 6;
        public const double SizeScrollBar = 6;
        public const double SizeStatusDot = 6;
        public const double SizeListRow = 46;
        public const double SizeCardHeaderHeight = 44;
        public const double SizeAvatar = 38;
        public const double SizeAccountCard = 60;
        public const double SizeBadge = 30;
        public const double SizeDock = 36;
        public const double SizeNetworkTab = 32;
        public const double SizeNetworkTabExpanded = 112;
        public const double SizeToastMaxWidth = 720;
        public const double SizeTaskDrawer = 400;
        public const double SizeModal = 760;
        public const double SizeModalSmall = 480;

        public const double CornerRadiusWindow = 12;
        public const double CornerRadiusCard = 14;
        public const double CornerRadiusNested = 12;
        public const double CornerRadiusControl = 10;
        public const double CornerRadiusButton = CornerRadiusControl;
        public const double CornerRadiusIconButton = 10;
        public const double CornerRadiusDock = 11;
        public const double CornerRadiusPill = 18;
        public const double CornerRadiusTabs = 20;
        public const double CornerRadiusTab = 15;
        public const double CornerRadiusSearch = 17;
        public const double CornerRadiusBadge = 5;
        public const double CornerRadiusListRow = 10;
        public const double CornerRadiusProgress = 8;
        public const double CornerRadiusSwitch = 11;
        public const double CornerRadiusModal = 18;
        public const double CornerRadiusToast = 18;
        public const double CornerRadiusNetworkBar = 24;
        public const double CornerRadiusNetworkTab = 16;

        public const double SpacingPage = 22;
        public const double SpacingPanelTop = 18;
        public const double SpacingCard = 16;
        public const double SpacingNested = 12;
        public const double SpacingItem = 8;
        public const double SpacingCaption = 4;
        public const double SpacingControl = 12;
        public const double SpacingButtonHorizontal = 12;
        public const double SpacingButtonVertical = 7;
        public const double SpacingSmallButtonHorizontal = 14;
        public const double SpacingSmallButtonVertical = 5;
        public const double SpacingIconGap = 7;
        public const double SpacingBlock = 16;
        public const double SpacingSectionTitle = 8;
        public const double SpacingListRow = 3;
        public const double SpacingToastHorizontal = 18;
        public const double SpacingToastVertical = 9;

        public const double FontSizeBody = 14;
        public const double FontSizeControl = 13;
        public const double FontSizeCaption = 12;
        public const double FontSizeSmall = 11;
        public const double FontSizeMicro = 10.5;
        public const double FontSizeTiny = 9.5;
        public const double FontSizeButtonSmall = 12.5;
        public const double FontSizeBrand = 14.5;
        public const double FontSizeTitle = 21;
        public const double FontSizeSectionTitle = 17;
        public const double FontSizeCardTitle = 15;
        public const double FontSizeAccountName = 13.5;
        public const double FontSizeNewsTitle = 26;
        public const double FontSizeNewsTitleCompact = 22;
        public const string FontFamily = "Segoe UI, Microsoft YaHei UI, Microsoft YaHei";
        public const string FontFamilyMono = "Consolas, Microsoft YaHei UI";

        public const double NotificationSeconds = 2.8;
        public const double ToastSeconds = NotificationSeconds;
        public const double DurationPressSeconds = 0.12;
        public const double DurationControlSeconds = 0.16;
        public const double DurationColorSeconds = 0.2;
        public const double DurationDrawerSeconds = 0.22;
        public const double DurationTransitionSeconds = 0.25;
        public const double EaseControlX1 = 0.32;
        public const double EaseControlY1 = 0.94;
        public const double EaseControlX2 = 0.36;
        public const double EaseControlY2 = 1;
    }
}
