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

        public const string ColorMpTitle = "#FFEEF2FB";
        public const string ColorMpCardBackground = "#05FFFFFF";
        public const string ColorMpCardBorder = "#0EFFFFFF";
        public const string ColorMpCardInset = "#08FFFFFF";
        public const string ColorMpCardHeadTitle = "#FFE4E9F5";
        public const string ColorMpCoreCardTop = "#0DFFFFFF";
        public const string ColorMpCoreCardBottom = "#06FFFFFF";
        public const string ColorMpCoreSkinSolid = "#FF101421";
        public const string ColorMpCoreSkinStart = "#3393A7FF";
        public const string ColorMpCoreSkinEnd = "#0F6E87FF";
        public const string ColorMpCoreSkinRing = "#3D93A7FF";
        public const string ColorMpCoreSkinInset = "#14FFFFFF";
        public const string ColorMpCoreSkinShadow = "#66000000";
        public const string ColorMpCoreName = "#FFEDF1FA";
        public const string ColorMpAvatarStart = "#FF6F8DFF";
        public const string ColorMpAvatarEnd = "#FF3F57C9";
        public const string ColorMpAvatarInsetTop = "#42FFFFFF";
        public const string ColorMpAvatarInsetBottom = "#2E000000";
        public const string ColorMpAvatarShadow = "#57000000";
        public const string ColorMpPresenceOnline = "#FF63C894";
        public const string ColorMpPresenceIdle = "#FFD9B45F";
        public const string ColorMpPresenceRing = "#FF0A0C11";
        public const string ColorMpOfflineName = "#FF9AA4B8";
        public const string ColorMpFriendSub = "#FF5F697E";
        public const string ColorMpNote = "#FF6B7488";
        public const string ColorMpRoomDotHalo = "#09FFFFFF";
        public const string ColorMpPickerBackground = "#08FFFFFF";
        public const string ColorMpPickerHover = "#0FFFFFFF";
        public const string ColorMpPickerHoverBorder = "#1AFFFFFF";
        public const string ColorMpPickerInset = "#08FFFFFF";
        public const string ColorMpPickerCaption = "#FF8E99B2";
        public const string ColorMpSecondaryBackground = "#07FFFFFF";
        public const string ColorMpSecondaryHover = "#10FFFFFF";
        public const string ColorMpSecondaryBorderHover = "#1AFFFFFF";
        public const string ColorMpPrimaryInsetTop = "#3DFFFFFF";
        public const string ColorMpPrimaryInsetBottom = "#29000000";
        public const string ColorMpPrimaryShadow = "#336E87FF";
        public const string ColorMpPrimaryShadowHover = "#576E87FF";
        public const string ColorMpPrimaryHoverInsetTop = "#47FFFFFF";
        public const string ColorMpPrimaryFocusRing = "#E6A3B2FF";
        public const string ColorMpJoinInputBackground = "#08FFFFFF";
        public const string ColorMpJoinInputHover = "#0DFFFFFF";
        public const string ColorMpJoinInputFocus = "#0FFFFFFF";
        public const string ColorMpJoinInputFocusBorder = "#6B93A7FF";
        public const string ColorMpFieldPlaceholder = "#FF5F697E";
        public const string ColorMpLogBackground = "#47000000";
        public const string ColorMpLogBorder = "#09FFFFFF";
        public const string ColorMpLogInset = "#05FFFFFF";
        public const string ColorMpLogText = "#FF7C88A3";
        public const string ColorMpLogMuted = "#FF575F72";
        public const string ColorMpLogButtonActiveBackground = "#1A93A7FF";
        public const string ColorMpLogButtonActiveBorder = "#4D93A7FF";
        public const string ColorMpLogButtonActiveText = "#FFE6ECFA";
        public const string ColorMpNetBarHoverBackground = "#F7181C27";
        public const string ColorMpNetBarBorder = "#16FFFFFF";
        public const string ColorMpNetBarHoverBorder = "#4793A7FF";
        public const string ColorMpNetBarLabel = "#FFC3CBDD";
        public const string ColorMpNetBarHoverRow = "#0BFFFFFF";
        public const string ColorMpNetBarFocusRing = "#8C93A7FF";
        public const string ColorMpNetBarShadowDeep = "#80000000";
        public const string ColorMpNetBarShadowSoft = "#5C000000";
        public const string ColorMpNetBarInset = "#0EFFFFFF";
        public const string ColorMpNetBarShadowDeepHover = "#8F000000";
        public const string ColorMpNetBarShadowSoftHover = "#61000000";
        public const string ColorMpNetBarInsetHover = "#12FFFFFF";
        public const string ColorMpNetPillShadow = "#61000000";
        public const string ColorMpNetPillInset = "#17FFFFFF";
        public const string ColorMpEmptyCardTop = "#0AFFFFFF";
        public const string ColorMpEmptyCardBottom = "#04FFFFFF";
        public const string ColorMpEmptyCardInset = "#0BFFFFFF";
        public const string ColorMpEmptyCardShadow = "#57000000";
        public const string ColorMpEmptyIconStart = "#2693A7FF";
        public const string ColorMpEmptyIconEnd = "#0B93A7FF";
        public const string ColorMpEmptyIconInset = "#13FFFFFF";
        public const string ColorMpEmptyIconShadow = "#246E87FF";
        public const string ColorMpEmptyTagBackground = "#09FFFFFF";
        public const string ColorMpRuleStart = "#7593A7FF";
        public const string ColorMpRuleMiddle = "#2993A7FF";
        public const string ColorMpRuleEnd = "#0093A7FF";
        public const string ColorMpPickerIconStart = "#FF8593FF";
        public const string ColorMpPickerIconEnd = "#FF5A6CE6";

        public const string AccentMoonlight = "#FF93A7FF";
        public const string AccentGrass = "#FF63B850";
        public const string AccentEnder = "#FF7C5CFA";
        public const string AccentLava = "#FFF08A24";
        public const string AccentSakura = "#FFE5568B";
        public const string AccentPrismarine = "#FF0EA5B7";
        public const string AccentRedstone = "#FFD9483B";
        public const string AccentObsidian = "#FF3C4454";

        public const string ColorNoteBackground = "#0D93A7FF";
        public const string ColorNoteBorder = "#1F93A7FF";
        public const string ColorNoteText = "#FF8B97B2";
        public const string ColorNoteWarnBackground = "#0ED9B45F";
        public const string ColorNoteWarnBorder = "#29D9B45F";
        public const string ColorNoteWarnText = "#FFA99878";
        public const string ColorNoteWarnIcon = "#FFD9B45F";
        public const string ColorSwitchTrack = "#13FFFFFF";
        public const string ColorSwitchTrackChecked = "#6B93A7FF";
        public const string ColorSwitchBorderChecked = "#8093A7FF";
        public const string ColorSwitchThumb = "#FFA8B2C6";
        public const string ColorSwitchThumbChecked = "#FFEEF2FF";
        public const string ColorSegActive = "#1F93A7FF";
        public const string ColorSegActiveText = "#FFF2F6FF";
        public const string ColorSliderThumb = "#FFDBE3FF";
        public const string ColorSliderTrack = "#12FFFFFF";
        public const string ColorSliderFill = "#B893A7FF";
        public const string ColorRangeValue = "#FF9AA4B8";
        public const string ColorSaveIdleDot = "#FF5F697E";
        public const string ColorSaveDone = "#FF9EC9B1";
        public const string ColorSaveDoneDot = "#FF65C99A";
        public const string ColorSaveDoneGlow = "#1F65C99A";
        public const string ColorTextDim = "#FF79839A";
        public const string ColorTextFaint = "#FF616B80";
        public const string ColorTabTextActive = "#FFF4F6FC";
        public const string ColorBrandName = "#FFF1F4FB";
        public const string ColorTabBarStart = "#0DFFFFFF";
        public const string ColorTabBarEnd = "#04FFFFFF";
        public const string ColorTabBarBorder = "#0DFFFFFF";
        public const string ColorTabBarInsetTop = "#0CFFFFFF";
        public const string ColorTabBarInsetBottom = "#48000000";
        public const string ColorSearchHover = "#0DFFFFFF";
        public const string ColorSearchFocus = "#0FFFFFFF";
        public const string ColorSearchFocusBorder = "#6193A7FF";
        public const string ColorSearchPlaceholder = "#FF6A7590";
        public const string ColorSearchKbdBackground = "#09FFFFFF";
        public const string ColorPlayStart = "#FF93A4F7";
        public const string ColorPlayMiddle = "#FF7C8DF2";
        public const string ColorPlayEnd = "#FF6A79E6";
        public const string ColorPlayShadow = "#3D6E87FF";
        public const string ColorPlayShadowHover = "#616E87FF";
        public const string ColorAccountCardTop = "#0DFFFFFF";
        public const string ColorAccountCardBottom = "#06FFFFFF";
        public const string ColorAccountMenuBorder = "#17FFFFFF";
        public const string ColorAccountMenuHover = "#11FFFFFF";
        public const string ColorAccountMenuShadowDeep = "#9E000000";
        public const string ColorAccountMenuShadowSoft = "#66000000";
        public const string ColorAccountMenuInset = "#0DFFFFFF";
        public const string ColorVersionIconFabricStart = "#FF8593FF";
        public const string ColorVersionIconFabricEnd = "#FF5A6CE6";
        public const string ColorVersionIconForgeStart = "#FFF2A868";
        public const string ColorVersionIconForgeEnd = "#FFD1782A";
        public const string ColorVersionIconNeoForgeStart = "#FF74D6A6";
        public const string ColorVersionIconNeoForgeEnd = "#FF2F9F72";
        public const string ColorVersionIconVanillaStart = "#FFA6AEC2";
        public const string ColorVersionIconVanillaEnd = "#FF6B7488";
        public const string ColorVersionIconOptiFineStart = "#FFF4D868";
        public const string ColorVersionIconOptiFineEnd = "#FFC9A423";
        public const string ColorVersionIconTextShadow = "#47000000";
        public const string ColorVerName = "#FFDBE1EE";
        public const string ColorVerNameActive = "#FFF3F6FE";
        public const string ColorVerSub = "#FF5F697E";
        public const string ColorVerSubActive = "#FF7C88A3";
        public const string ColorVersionActiveTop = "#1D93A7FF";
        public const string ColorVersionActiveBottom = "#0D93A7FF";
        public const string ColorVersionCardBackground = "#04FFFFFF";
        public const string ColorVersionCardBorder = "#0EFFFFFF";
        public const string ColorVersionIconInsetTop = "#42FFFFFF";
        public const string ColorVersionIconInsetBottom = "#2E000000";
        public const string ColorGhostBackground = "#07FFFFFF";
        public const string ColorGhostBackgroundHover = "#10FFFFFF";
        public const string ColorGhostBorderHover = "#1AFFFFFF";
        public const string ColorNewsCardBackground = "#05FFFFFF";
        public const string ColorNewsTitleText = "#FFE4E9F5";
        public const string ColorNewsHeadline = "#FFF2F5FC";
        public const string ColorNewsGlowPrimary = "#3393A7FF";
        public const string ColorNewsGlowSecondary = "#29566CC6";
        public const string ColorNewsGridLine = "#07FFFFFF";
        public const string ColorNewsGridFade = "#D90B101C";
        public const string ColorNewsButtonHover = "#23FFFFFF";
        public const string ColorNewsButtonBorderHover = "#42FFFFFF";
        public const string ColorNewsCardInset = "#08FFFFFF";
        public const string ColorDockBackground = "#F00E1119";
        public const string ColorDockBackgroundHover = "#E6202534";
        public const string ColorDockBorderHover = "#5793A7FF";
        public const string ColorDockInset = "#0BFFFFFF";
        public const string ColorDockIconHover = "#FFDDE4F6";
        public const string ColorListHeadBackground = "#09FFFFFF";
        public const string ColorListHeadHover = "#0DFFFFFF";
        public const string ColorListHeadFocus = "#0FFFFFFF";
        public const string ColorListHeadFocusBorder = "#6693A7FF";
        public const string ColorListHeadPlaceholder = "#FF616B80";
        public const string ColorWindowControlHover = "#12FFFFFF";
        public const string ColorWindowControlActive = "#1AFFFFFF";
        public const string ColorBackgroundGlowTop = "#1B7A91FF";
        public const string ColorBackgroundGlowLeft = "#0E93A7FF";
        public const string ColorBackgroundGlowRight = "#0C7696FF";
        public const string ColorScrimStrong = "#CC08090D";
        public const string ColorCardSurface = "#05FFFFFF";
        public const string ColorCardSurfaceHover = "#08FFFFFF";
        public const string ColorCardBorder = "#0EFFFFFF";
        public const string ColorCardBorderStrong = "#17FFFFFF";
        public const string ColorFieldBackground = "#0AFFFFFF";
        public const string ColorFieldBackgroundHover = "#0DFFFFFF";
        public const string ColorFieldBorder = "#0EFFFFFF";
        public const string ColorFieldBorderFocus = "#6193A7FF";
        public const string ColorFieldPlaceholder = "#FF616B80";
        public const string ColorNewsTopShade = "#EB090B12";
        public const string ColorNewsBottomShadeMiddle = "#8008090D";
        public const string ColorNewsBottomShadeEnd = "#E008090D";
        public const string ColorPlayStartHover = "#FF9DACF9";
        public const string ColorPlayMiddleHover = "#FF8A99F4";
        public const string ColorPlayEndHover = "#FF7A87EA";
        public const string ColorAccountSkinFrame = "#13FFFFFF";
        public const string ColorAccountSkinShadow = "#66000000";
        public const string ColorAccountNameText = "#FFEDF1FA";
        public const string ColorAccountDot = "#FF6D7891";
        public const string ColorMenuText = "#FFB7C0D4";
        public const string ColorMenuItemHover = "#11FFFFFF";
        public const string ColorNewsDescText = "#A8CED0E8";
        public const string ColorNewsButtonText = "#FFE8EDFA";
        public const string ColorWidgetBackground = "#05FFFFFF";
        public const string ColorWidgetBorder = "#0EFFFFFF";
        public const string ColorDlRailTop = "#0AFFFFFF";
        public const string ColorDlRailBottom = "#04FFFFFF";
        public const string ColorDlRailInset = "#0CFFFFFF";
        public const string ColorDlListbox = "#04FFFFFF";
        public const string ColorDlRowHover = "#0AFFFFFF";
        public const string ColorDlTitle = "#FFEEF2FB";
        public const string ColorDlBadgeText = "#FFC6D2FF";
        public const string ColorDlBadgeTextHover = "#FFE8EEFF";
        public const string ColorDlBadgeTop = "#3393A7FF";
        public const string ColorDlBadgeBottom = "#0D93A7FF";
        public const string ColorDlBadgeBorder = "#2E93A7FF";
        public const string ColorDlBadgeBorderHover = "#5793A7FF";

        public const string ColorDlLoaderBackground = "#07FFFFFF";
        public const string ColorDlLoaderBackgroundHover = "#0EFFFFFF";
        public const string ColorDlLoaderActive = "#1F93A7FF";
        public const string ColorDlLoaderActiveBorder = "#6693A7FF";
        public const string ColorDlTargetBackground = "#38000000";
        public const string ColorDlFactBackground = "#FF0D1017";
        public const string ColorDlNoteBackground = "#0D93A7FF";
        public const string ColorDlNoteBorder = "#1F93A7FF";
        public const string ColorMrLogBackground = "#47000000";
        public const string ColorAccountOptionBackground = "#05FFFFFF";
        public const string ColorAccountOptionHover = "#0DFFFFFF";
        public const string ColorAccountCurrentText = "#9FB0FF";
        public const string ColorAccountAvatarText = "#F2FFFFFF";
        public const string ColorMirrorTagBackground = "#0F93A7FF";
        public const string ColorMirrorTagBorder = "#2993A7FF";
        public const string ColorMirrorTagText = "#FF9FB0FF";
        public const string ColorNoteStrong = "#FFCBD6F5";
        public const string ColorToastWarn = "#FFD9B45F";
        public const string ColorNoBlurTopbar = "#F708090D";
        public const string ColorNoBlurDialog = "#FE10131B";
        public const string ColorNoBlurDrawer = "#FE0B0D13";
        public const string ColorNoBlurToast = "#FE12161F";
        public const string ColorAccountOfflineTop = "#FFB57B4A";
        public const string ColorAccountOfflineBottom = "#FF8A5B32";
        public const string ColorAccountMicrosoftTop = "#FF6F8DFF";
        public const string ColorAccountMicrosoftBottom = "#FF3F57C9";
        public const string ColorAccountYggdrasilTop = "#FF74D6A6";
        public const string ColorAccountYggdrasilBottom = "#FF2F9F72";
        public const string ColorPrimaryTop = "#FF93A4F7";
        public const string ColorPrimaryMid = "#FF7C8DF2";
        public const string ColorPrimaryBottom = "#FF6A79E6";
        public const string ColorPrimaryText = "#FF0A0E1A";
        public const string ColorPrimaryBorderHover = "#33FFFFFF";
        public const string ColorDlRowName = "#FFE6EBF7";
        public const string ColorDlSub = "#FF79839A";
        public const string ColorDlGetBackground = "#1793A7FF";
        public const string ColorDlGetBackgroundHover = "#2E93A7FF";
        public const string ColorDlGetBorder = "#4293A7FF";
        public const string ColorDlGetBorderHover = "#7393A7FF";
        public const string ColorDlGetText = "#FFDBE3FF";
        public const string ColorDlGetTextHover = "#FFF2F6FF";
        public const string ColorDlPillActive = "#1C93A7FF";
        public const string ColorDlPillActiveBorder = "#4793A7FF";
        public const string ColorDlPillActiveText = "#FFF2F5FF";
        public const string ColorDlPillHover = "#0BFFFFFF";
        public const string ColorDlFilterBackground = "#05FFFFFF";
        public const string ColorDlFilterBorder = "#0EFFFFFF";
        public const string ColorDlResIconTop = "#2E93A7FF";
        public const string ColorDlResIconBottom = "#0B93A7FF";
        public const string ColorDlTagBackground = "#09FFFFFF";
        public const string ColorDlTagBorder = "#09FFFFFF";
        public const string ColorDlTagText = "#FF8590A8";
        public const string ColorDlTagSourceBackground = "#1293A7FF";
        public const string ColorDlTagSourceBorder = "#2E93A7FF";
        public const string ColorDlTagSourceText = "#FF9FB0FF";
        public const string ColorDlEmptyIconBackground = "#1493A7FF";
        public const string ColorDlEmptyIconBorder = "#2993A7FF";
        public const string ColorDlHint = "#FF79839A";
        public const string ColorDlSelectText = "#FFB7C0D4";
        public const string ColorDlSelectArrow = "#FF79839A";
        public const string ColorDlTasksActiveBackground = "#1A93A7FF";
        public const string ColorDlTasksActiveBorder = "#4D93A7FF";
        public const string ColorDlTasksActiveText = "#FFE6ECFA";
        public const string ColorDlBadgePopBackground = "#2E93A7FF";
        public const string ColorDlBadgePopBorder = "#4D93A7FF";
        public const string ColorDlBadgePopText = "#FFCFD9FF";
        public const string ColorDrawerBackground = "#F90B0D13";
        public const string ColorDrawerBorder = "#13FFFFFF";
        public const string ColorDrawerScrim = "#7304060B";
        public const string ColorTaskBackground = "#06FFFFFF";
        public const string ColorTaskTrack = "#12FFFFFF";
        public const string ColorTaskProgressStart = "#FF7C8DF2";
        public const string ColorTaskProgressEnd = "#FF93A7FF";
        public const string ColorToastBackground = "#F512161F";
        public const string ColorToastBorder = "#17FFFFFF";
        public const string ColorDialogScrim = "#9E04060B";

        public const double CornerRadiusAccount = 14;
        public const double CornerRadiusVersionBox = 14;
        public const double CornerRadiusPlay = 12;
        public const double CornerRadiusGhostButton = 11;
        public const double CornerRadiusNewsCard = 16;
        public const double CornerRadiusAccountSkin = 9;
        public const double CornerRadiusVersionIcon = 8;
        public const double CornerRadiusMenu = 12;
        public const double CornerRadiusFullPill = 999;
        public const double CornerRadiusNewsButton = 9;

        public const double SizeTabPadding = 17;
        public const double SizeAccountMore = 27;
        public const double SizeVersionIcon = 30;
        public const double SizeVersionGear = 24;
        public const double SizeListHeadSearch = 27;
        public const double SizeNewsButton = 33;
        public const double SizeAccountSkin = 38;
        public const double SizeDockButton = 36;
        public const double SizeDockIconDesign = 16;
        public const double SizeWindowControl = 30;

        public const double DurationPanelSeconds = 0.3;
        public const double DurationTabPillSeconds = 0.3;
        public const double DurationSearchWidthSeconds = 0.34;
        public const double DurationMenuSeconds = 0.2;
        public const double DurationGearSeconds = 0.3;
        public const double EaseSpringX1 = 0.34;
        public const double EaseSpringY1 = 1.18;
        public const double EaseSpringX2 = 0.4;
        public const double EaseSpringY2 = 1;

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
