using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace MoonLauncher.ViewModels.Ui
{
    public static class ThemeTokens
    {
        public static string ColorTransparent { get; private set; } = "#00000000";
        public static string ColorBackground { get; private set; } = "#8CF3F5F8";
        public static string ColorBackgroundWashStart { get; private set; } = "#D9FFFFFF";
        public static string ColorBackgroundWashEnd { get; private set; } = "#73FFFFFF";
        public static string ColorBackgroundGlowPrimary { get; private set; } = "#1B7A91FF";
        public static string ColorBackgroundGlowSecondary { get; private set; } = "#0C7696FF";
        public static string ColorTopBarBackgroundStart { get; private set; } = "#8CFFFFFF";
        public static string ColorTopBarBackgroundEnd { get; private set; } = "#8CF5F7FA";
        public static string ColorTopBarBackgroundCompact { get; private set; } = "#F0FAFBFD";
        public static string ColorSurface { get; private set; } = "#0A000000";
        public static string ColorCard { get; private set; } = ColorSurface;
        public static string ColorControlHover { get; private set; } = "#0F000000";
        public static string ColorCardHover { get; private set; } = ColorControlHover;
        public static string ColorElevated { get; private set; } = "#14000000";
        public static string ColorDialog { get; private set; } = "#F9FFFFFF";
        public static string ColorScrim { get; private set; } = "#66000000";
        public static string ColorBorder { get; private set; } = "#17000000";
        public static string ColorControlBorder { get; private set; } = ColorBorder;
        public static string ColorLine { get; private set; } = "#0E000000";
        public static string ColorLineStrong { get; private set; } = "#24000000";
        public static string ColorControlTrack { get; private set; } = ColorControlBorder;
        public static string ColorTextPrimary { get; private set; } = "#FF1F2430";
        public static string ColorTextSecondary { get; private set; } = "#FF4E586C";
        public static string ColorTextTertiary { get; private set; } = "#FF707A8E";
        public static string ColorTextDisabled { get; private set; } = "#FF8B95A9";
        public static string ColorOnAccent { get; private set; } = "#FF0A0E1A";
        public static string ColorAccentForeground { get; private set; } = ColorOnAccent;
        public static string ColorDanger { get; private set; } = "#FFE5484D";
        public static string ColorSuccess { get; private set; } = "#FF34A47B";
        public static string ColorWarning { get; private set; } = "#FFB45309";
        public static string ColorTypeBadgeReleaseBackground { get; private set; } = "#1434A47B";
        public static string ColorTypeBadgeBetaBackground { get; private set; } = "#14B45309";
        public static string ColorTypeBadgeAlphaBackground { get; private set; } = "#14E5484D";
        public static string ColorSelection { get; private set; } = "#4293A7FF";
        public static string ColorFocusHalo { get; private set; } = "#1C93A7FF";
        public static string ColorInputFocusHalo { get; private set; } = "#1A93A7FF";
        public static string ColorScrollBar { get; private set; } = "#33000000";
        public static string ColorScrollBarHover { get; private set; } = "#4D000000";
        public static string ColorWindowShadow { get; private set; } = "#99000000";
        public static string ColorPopupShadow { get; private set; } = "#88000000";
        public static string ColorDrawerShadow { get; private set; } = "#55000000";
        public static string ColorDockShadow { get; private set; } = "#66000000";
        public static string ColorTopBarHighlight { get; private set; } = "#08000000";
        public static string ColorAccentLineTransparent { get; private set; } = "#0093A7FF";
        public static string ColorAccentLineSoft { get; private set; } = "#2493A7FF";
        public static string ColorAccentLineStrong { get; private set; } = "#3D93A7FF";
        public static string ColorBrandGlow { get; private set; } = "#8093A7FF";
        public static string ColorVersionBadgeText { get; private set; } = "#FF5C6678";
        public static string ColorVersionBadgeBackground { get; private set; } = "#0B000000";
        public static string ColorTabPillBorder { get; private set; } = "#3DFFFFFF";
        public static string ColorTabPillStart { get; private set; } = "#FF93A4F7";
        public static string ColorTabPillEnd { get; private set; } = "#FF6A79E6";
        public static string ColorSearchBackground { get; private set; } = "#0F000000";
        public static string ColorKeyboardBackground { get; private set; } = "#0A000000";
        public static string ColorDangerHover { get; private set; } = "#26E5484D";
        public static string ColorPrimaryBorder { get; private set; } = "#24000000";
        public static string ColorPrimaryPressedText { get; private set; } = "#FFFFFFFF";
        public static string ColorVersionBox { get; private set; } = "#06000000";
        public static string ColorVersionRowHover { get; private set; } = "#0A000000";
        public static string ColorVersionRowActiveBorder { get; private set; } = "#5793A7FF";
        public static string ColorVersionBadgeBorder { get; private set; } = "#16000000";
        public static string ColorVersionBadgeTextBright { get; private set; } = "#FFF2F5FC";
        public static string ColorAvatarBackground { get; private set; } = "#FFE4E9F2";
        public static string ColorAccountStatus { get; private set; } = "#FF8A94A8";
        public static string ColorNewsRuleStart { get; private set; } = "#7593A7FF";
        public static string ColorNewsRuleMiddle { get; private set; } = "#2993A7FF";
        public static string ColorNewsRuleEnd { get; private set; } = "#0093A7FF";
        public static string ColorRoomPickHover { get; private set; } = "#0E000000";
        public static string ColorRoomState { get; private set; } = "#FF7A8498";
        public static string ColorRoomText { get; private set; } = "#FF2A3040";
        public static string ColorConnectionLog { get; private set; } = "#66FFFFFF";
        public static string ColorNetworkBar { get; private set; } = "#B3FFFFFF";
        public static string ColorNetworkTabText { get; private set; } = "#FF1F2430";
        public static string ColorPlaceholderBorder { get; private set; } = "#3893A7FF";
        public static string ColorPlaceholderText { get; private set; } = "#FF8A94A8";
        public static string ColorPlaceholderTag { get; private set; } = "#FF707A8E";
        public static string ColorLogBackground { get; private set; } = "#FF05060A";
        public static string ColorMoonGradientStart { get; private set; } = "#FF93A4F7";
        public static string ColorMoonGradientMiddle { get; private set; } = "#FF7C8DF2";
        public static string ColorMoonGradientEnd { get; private set; } = "#FF6A79E6";

        public static string ColorMpTitle { get; private set; } = "#FF1F2430";
        public static string ColorMpCardBackground { get; private set; } = "#06000000";
        public static string ColorMpCardBorder { get; private set; } = "#0E000000";
        public static string ColorMpCardInset { get; private set; } = "#08000000";
        public static string ColorMpCardHeadTitle { get; private set; } = "#FF1F2430";
        public static string ColorMpCoreCardTop { get; private set; } = "#0D000000";
        public static string ColorMpCoreCardBottom { get; private set; } = "#06000000";
        public static string ColorMpCoreSkinSolid { get; private set; } = "#FFE8ECF4";
        public static string ColorMpCoreSkinStart { get; private set; } = "#3393A7FF";
        public static string ColorMpCoreSkinEnd { get; private set; } = "#0F6E87FF";
        public static string ColorMpCoreSkinRing { get; private set; } = "#3D93A7FF";
        public static string ColorMpCoreSkinInset { get; private set; } = "#14FFFFFF";
        public static string ColorMpCoreSkinShadow { get; private set; } = "#66000000";
        public static string ColorMpCoreName { get; private set; } = "#FF1F2430";
        public static string ColorMpAvatarStart { get; private set; } = "#FF6F8DFF";
        public static string ColorMpAvatarEnd { get; private set; } = "#FF3F57C9";
        public static string ColorMpAvatarInsetTop { get; private set; } = "#42FFFFFF";
        public static string ColorMpAvatarInsetBottom { get; private set; } = "#2E000000";
        public static string ColorMpAvatarShadow { get; private set; } = "#57000000";
        public static string ColorMpPresenceOnline { get; private set; } = "#FF63C894";
        public static string ColorMpPresenceIdle { get; private set; } = "#FFD9B45F";
        public static string ColorMpPresenceRing { get; private set; } = "#FF0A0C11";
        public static string ColorMpOfflineName { get; private set; } = "#FF707A8E";
        public static string ColorMpFriendSub { get; private set; } = "#FF7A8498";
        public static string ColorMpNote { get; private set; } = "#FF8A94A8";
        public static string ColorMpRoomDotHalo { get; private set; } = "#09000000";
        public static string ColorMpPickerBackground { get; private set; } = "#08000000";
        public static string ColorMpPickerHover { get; private set; } = "#0F000000";
        public static string ColorMpPickerHoverBorder { get; private set; } = "#1A000000";
        public static string ColorMpPickerInset { get; private set; } = "#08000000";
        public static string ColorMpPickerCaption { get; private set; } = "#FF5C6678";
        public static string ColorMpSecondaryBackground { get; private set; } = "#07000000";
        public static string ColorMpSecondaryHover { get; private set; } = "#0F000000";
        public static string ColorMpSecondaryBorderHover { get; private set; } = "#1A000000";
        public static string ColorMpPrimaryInsetTop { get; private set; } = "#3DFFFFFF";
        public static string ColorMpPrimaryInsetBottom { get; private set; } = "#29000000";
        public static string ColorMpPrimaryShadow { get; private set; } = "#336E87FF";
        public static string ColorMpPrimaryShadowHover { get; private set; } = "#576E87FF";
        public static string ColorMpPrimaryHoverInsetTop { get; private set; } = "#47FFFFFF";
        public static string ColorMpPrimaryFocusRing { get; private set; } = "#E6A3B2FF";
        public static string ColorMpJoinInputBackground { get; private set; } = "#08000000";
        public static string ColorMpJoinInputHover { get; private set; } = "#0D000000";
        public static string ColorMpJoinInputFocus { get; private set; } = "#0F000000";
        public static string ColorMpJoinInputFocusBorder { get; private set; } = "#6B93A7FF";
        public static string ColorMpFieldPlaceholder { get; private set; } = "#FF8A94A8";
        public static string ColorMpLogBackground { get; private set; } = "#66FFFFFF";
        public static string ColorMpLogBorder { get; private set; } = "#09000000";
        public static string ColorMpLogInset { get; private set; } = "#05000000";
        public static string ColorMpLogText { get; private set; } = "#FF5C6678";
        public static string ColorMpLogMuted { get; private set; } = "#FF8A94A8";
        public static string ColorMpLogButtonActiveBackground { get; private set; } = "#1A93A7FF";
        public static string ColorMpLogButtonActiveBorder { get; private set; } = "#4D93A7FF";
        public static string ColorMpLogButtonActiveText { get; private set; } = "#FFE6ECFA";
        public static string ColorMpNetBarHoverBackground { get; private set; } = "#F2FFFFFF";
        public static string ColorMpNetBarBorder { get; private set; } = "#16000000";
        public static string ColorMpNetBarHoverBorder { get; private set; } = "#4793A7FF";
        public static string ColorMpNetBarLabel { get; private set; } = "#FF4E586C";
        public static string ColorMpNetBarHoverRow { get; private set; } = "#0B000000";
        public static string ColorMpNetBarFocusRing { get; private set; } = "#8C93A7FF";
        public static string ColorMpNetBarShadowDeep { get; private set; } = "#40000000";
        public static string ColorMpNetBarShadowSoft { get; private set; } = "#2E000000";
        public static string ColorMpNetBarInset { get; private set; } = "#0E000000";
        public static string ColorMpNetBarShadowDeepHover { get; private set; } = "#47000000";
        public static string ColorMpNetBarShadowSoftHover { get; private set; } = "#33000000";
        public static string ColorMpNetBarInsetHover { get; private set; } = "#12000000";
        public static string ColorMpNetPillShadow { get; private set; } = "#33000000";
        public static string ColorMpNetPillInset { get; private set; } = "#17000000";
        public static string ColorMpEmptyCardTop { get; private set; } = "#0A000000";
        public static string ColorMpEmptyCardBottom { get; private set; } = "#04000000";
        public static string ColorMpEmptyCardInset { get; private set; } = "#0B000000";
        public static string ColorMpEmptyCardShadow { get; private set; } = "#33000000";
        public static string ColorMpEmptyIconStart { get; private set; } = "#2693A7FF";
        public static string ColorMpEmptyIconEnd { get; private set; } = "#0B93A7FF";
        public static string ColorMpEmptyIconInset { get; private set; } = "#13FFFFFF";
        public static string ColorMpEmptyIconShadow { get; private set; } = "#246E87FF";
        public static string ColorMpEmptyTagBackground { get; private set; } = "#09000000";
        public static string ColorMpRuleStart { get; private set; } = "#7593A7FF";
        public static string ColorMpRuleMiddle { get; private set; } = "#2993A7FF";
        public static string ColorMpRuleEnd { get; private set; } = "#0093A7FF";
        public static string ColorMpPickerIconStart { get; private set; } = "#FF8593FF";
        public static string ColorMpPickerIconEnd { get; private set; } = "#FF5A6CE6";

        public const string AccentMoonlight = "#FF93A7FF";
        public const string AccentGrass = "#FF63B850";
        public const string AccentEnder = "#FF7C5CFA";
        public const string AccentLava = "#FFF08A24";
        public const string AccentSakura = "#FFE5568B";
        public const string AccentPrismarine = "#FF0EA5B7";
        public const string AccentRedstone = "#FFD9483B";
        public const string AccentObsidian = "#FF3C4454";

        public static string ColorNoteBackground { get; private set; } = "#0D93A7FF";
        public static string ColorNoteBorder { get; private set; } = "#1F93A7FF";
        public static string ColorNoteText { get; private set; } = "#FF5C6678";
        public static string ColorNoteWarnBackground { get; private set; } = "#0ED9B45F";
        public static string ColorNoteWarnBorder { get; private set; } = "#29D9B45F";
        public static string ColorNoteWarnText { get; private set; } = "#FF96622F";
        public static string ColorNoteWarnIcon { get; private set; } = "#FFC98A2D";
        public static string ColorSwitchTrack { get; private set; } = "#13000000";
        public static string ColorSwitchTrackChecked { get; private set; } = "#6B93A7FF";
        public static string ColorSwitchBorderChecked { get; private set; } = "#8093A7FF";
        public static string ColorSwitchThumb { get; private set; } = "#FF7A8498";
        public static string ColorSwitchThumbChecked { get; private set; } = "#FFEEF2FF";
        public static string ColorSegActive { get; private set; } = "#1F93A7FF";
        public static string ColorSegActiveText { get; private set; } = "#FFF2F6FF";
        public static string ColorSliderThumb { get; private set; } = "#FFDBE3FF";
        public static string ColorSliderTrack { get; private set; } = "#12000000";
        public static string ColorSliderFill { get; private set; } = "#B893A7FF";
        public static string ColorRangeValue { get; private set; } = "#FF707A8E";
        public static string ColorSaveIdleDot { get; private set; } = "#FF8A94A8";
        public static string ColorSaveDone { get; private set; } = "#FF3E9A76";
        public static string ColorSaveDoneDot { get; private set; } = "#FF34A47B";
        public static string ColorSaveDoneGlow { get; private set; } = "#1F65C99A";
        public static string ColorTextDim { get; private set; } = "#FF5C6678";
        public static string ColorTextFaint { get; private set; } = "#FF8A94A8";
        public static string ColorTabTextActive { get; private set; } = "#FFFFFFFF";
        public static string ColorBrandName { get; private set; } = "#FF1F2430";
        public static string ColorTabBarStart { get; private set; } = "#0D000000";
        public static string ColorTabBarEnd { get; private set; } = "#04000000";
        public static string ColorTabBarBorder { get; private set; } = "#0D000000";
        public static string ColorTabBarInsetTop { get; private set; } = "#0C000000";
        public static string ColorTabBarInsetBottom { get; private set; } = "#48000000";
        public static string ColorSearchHover { get; private set; } = "#14000000";
        public static string ColorSearchFocus { get; private set; } = "#17000000";
        public static string ColorSearchFocusBorder { get; private set; } = "#6193A7FF";
        public static string ColorSearchPlaceholder { get; private set; } = "#FF8A94A8";
        public static string ColorSearchKbdBackground { get; private set; } = "#09000000";
        public static string ColorPlayStart { get; private set; } = "#FF93A4F7";
        public static string ColorPlayMiddle { get; private set; } = "#FF7C8DF2";
        public static string ColorPlayEnd { get; private set; } = "#FF6A79E6";
        public static string ColorPlayShadow { get; private set; } = "#3D6E87FF";
        public static string ColorPlayShadowHover { get; private set; } = "#616E87FF";
        public static string ColorAccountCardTop { get; private set; } = "#0D000000";
        public static string ColorAccountCardBottom { get; private set; } = "#06000000";
        public static string ColorAccountMenuBorder { get; private set; } = "#17000000";
        public static string ColorAccountMenuHover { get; private set; } = "#11000000";
        public static string ColorAccountMenuShadowDeep { get; private set; } = "#3D000000";
        public static string ColorAccountMenuShadowSoft { get; private set; } = "#26000000";
        public static string ColorAccountMenuInset { get; private set; } = "#0D000000";
        public static string ColorVersionIconFabricStart { get; private set; } = "#FF8593FF";
        public static string ColorVersionIconFabricEnd { get; private set; } = "#FF5A6CE6";
        public static string ColorVersionIconForgeStart { get; private set; } = "#FFF2A868";
        public static string ColorVersionIconForgeEnd { get; private set; } = "#FFD1782A";
        public static string ColorVersionIconNeoForgeStart { get; private set; } = "#FF74D6A6";
        public static string ColorVersionIconNeoForgeEnd { get; private set; } = "#FF2F9F72";
        public static string ColorVersionIconVanillaStart { get; private set; } = "#FFA6AEC2";
        public static string ColorVersionIconVanillaEnd { get; private set; } = "#FF6B7488";
        public static string ColorVersionIconOptiFineStart { get; private set; } = "#FFF4D868";
        public static string ColorVersionIconOptiFineEnd { get; private set; } = "#FFC9A423";
        public static string ColorVersionIconTextShadow { get; private set; } = "#47000000";
        public static string ColorVerName { get; private set; } = "#FF2A3040";
        public static string ColorVerNameActive { get; private set; } = "#FFFFFFFF";
        public static string ColorVerSub { get; private set; } = "#FF7A8498";
        public static string ColorVerSubActive { get; private set; } = "#FFC3CFFF";
        public static string ColorVersionActiveTop { get; private set; } = "#1D93A7FF";
        public static string ColorVersionActiveBottom { get; private set; } = "#0D93A7FF";
        public static string ColorVersionCardBackground { get; private set; } = "#04000000";
        public static string ColorVersionCardBorder { get; private set; } = "#0E000000";
        public static string ColorVersionIconInsetTop { get; private set; } = "#42FFFFFF";
        public static string ColorVersionIconInsetBottom { get; private set; } = "#2E000000";
        public static string ColorGhostBackground { get; private set; } = "#07000000";
        public static string ColorGhostBackgroundHover { get; private set; } = "#0F000000";
        public static string ColorGhostBorderHover { get; private set; } = "#1A000000";
        public static string ColorNewsTitleText { get; private set; } = "#FF1F2430";
        public static string ColorNewsCardInset { get; private set; } = "#08000000";
        public static string ColorDockBackground { get; private set; } = "#F0FFFFFF";
        public static string ColorDockBackgroundHover { get; private set; } = "#E6EBF0F7";
        public static string ColorDockBorderHover { get; private set; } = "#5793A7FF";
        public static string ColorDockInset { get; private set; } = "#0B000000";
        public static string ColorDockIconHover { get; private set; } = "#FF1F2430";
        public static string ColorListHeadBackground { get; private set; } = "#09000000";
        public static string ColorListHeadHover { get; private set; } = "#0D000000";
        public static string ColorListHeadFocus { get; private set; } = "#0F000000";
        public static string ColorListHeadFocusBorder { get; private set; } = "#6693A7FF";
        public static string ColorListHeadPlaceholder { get; private set; } = "#FF8A94A8";
        public static string ColorWindowControlHover { get; private set; } = "#12000000";
        public static string ColorWindowControlActive { get; private set; } = "#1A000000";
        public static string ColorBackgroundGlowTop { get; private set; } = "#1B7A91FF";
        public static string ColorBackgroundGlowLeft { get; private set; } = "#0E93A7FF";
        public static string ColorBackgroundGlowRight { get; private set; } = "#0C7696FF";
        public static string ColorScrimStrong { get; private set; } = "#99000000";
        public static string ColorCardSurface { get; private set; } = "#06000000";
        public static string ColorCardSurfaceHover { get; private set; } = "#08000000";
        public static string ColorCardBorder { get; private set; } = "#0E000000";
        public static string ColorCardBorderStrong { get; private set; } = "#17000000";
        public static string ColorFieldBackground { get; private set; } = "#0A000000";
        public static string ColorFieldBackgroundHover { get; private set; } = "#0D000000";
        public static string ColorFieldBorder { get; private set; } = "#0E000000";
        public static string ColorFieldBorderFocus { get; private set; } = "#6193A7FF";
        public static string ColorFieldPlaceholder { get; private set; } = "#FF8A94A8";
        public static string ColorPlayStartHover { get; private set; } = "#FF9DACF9";
        public static string ColorPlayMiddleHover { get; private set; } = "#FF8A99F4";
        public static string ColorPlayEndHover { get; private set; } = "#FF7A87EA";
        public static string ColorAccountSkinFrame { get; private set; } = "#1A000000";
        public static string ColorAccountSkinShadow { get; private set; } = "#33000000";
        public static string ColorAccountNameText { get; private set; } = "#FF1F2430";
        public static string ColorAccountDot { get; private set; } = "#FF8A94A8";
        public static string ColorMenuText { get; private set; } = "#FF4E586C";
        public static string ColorMenuItemHover { get; private set; } = "#11000000";
        public static string ColorWidgetBackground { get; private set; } = "#06000000";
        public static string ColorWidgetBorder { get; private set; } = "#0E000000";
        public static string ColorDlRailTop { get; private set; } = "#0A000000";
        public static string ColorDlRailBottom { get; private set; } = "#04000000";
        public static string ColorDlRailInset { get; private set; } = "#0C000000";
        public static string ColorDlListbox { get; private set; } = "#04000000";
        public static string ColorDlRowHover { get; private set; } = "#0A000000";
        public static string ColorDlTitle { get; private set; } = "#FF1F2430";
        public static string ColorDlBadgeText { get; private set; } = "#FFC6D2FF";
        public static string ColorDlBadgeTextHover { get; private set; } = "#FFE8EEFF";
        public static string ColorDlBadgeTop { get; private set; } = "#3393A7FF";
        public static string ColorDlBadgeBottom { get; private set; } = "#0D93A7FF";
        public static string ColorDlBadgeBorder { get; private set; } = "#2E93A7FF";
        public static string ColorDlBadgeBorderHover { get; private set; } = "#5793A7FF";

        public static string ColorDlLoaderBackground { get; private set; } = "#07000000";
        public static string ColorDlLoaderBackgroundHover { get; private set; } = "#0E000000";
        public static string ColorDlLoaderActive { get; private set; } = "#1F93A7FF";
        public static string ColorDlLoaderActiveBorder { get; private set; } = "#6693A7FF";
        public static string ColorDlTargetBackground { get; private set; } = "#14000000";
        public static string ColorDlFactBackground { get; private set; } = "#FFF0F2F6";
        public static string ColorDlNoteBackground { get; private set; } = "#0D93A7FF";
        public static string ColorDlNoteBorder { get; private set; } = "#1F93A7FF";
        public static string ColorMrLogBackground { get; private set; } = "#66FFFFFF";
        public static string ColorAccountOptionBackground { get; private set; } = "#06000000";
        public static string ColorAccountOptionHover { get; private set; } = "#0D000000";
        public static string ColorAccountCurrentText { get; private set; } = "#9FB0FF";
        public static string ColorAccountAvatarText { get; private set; } = "#F21F2430";
        public static string ColorMirrorTagBackground { get; private set; } = "#0F93A7FF";
        public static string ColorMirrorTagBorder { get; private set; } = "#2993A7FF";
        public static string ColorMirrorTagText { get; private set; } = "#FF9FB0FF";
        public static string ColorNoteStrong { get; private set; } = "#FF2A3040";
        public static string ColorToastWarn { get; private set; } = "#FFC98A2D";
        public static string ColorNoBlurTopbar { get; private set; } = "#FAF6F8FB";
        public static string ColorNoBlurDialog { get; private set; } = "#FEFFFFFF";
        public static string ColorNoBlurDrawer { get; private set; } = "#FEFFFFFF";
        public static string ColorNoBlurToast { get; private set; } = "#FEFFFFFF";
        public static string ColorNoBlurBackground { get; private set; } = "#FAF4F6F9";
        public static string ColorAccountOfflineTop { get; private set; } = "#FFB57B4A";
        public static string ColorAccountOfflineBottom { get; private set; } = "#FF8A5B32";
        public static string ColorAccountMicrosoftTop { get; private set; } = "#FF6F8DFF";
        public static string ColorAccountMicrosoftBottom { get; private set; } = "#FF3F57C9";
        public static string ColorAccountYggdrasilTop { get; private set; } = "#FF74D6A6";
        public static string ColorAccountYggdrasilBottom { get; private set; } = "#FF2F9F72";
        public static string ColorPrimaryTop { get; private set; } = "#FF93A4F7";
        public static string ColorPrimaryMid { get; private set; } = "#FF7C8DF2";
        public static string ColorPrimaryBottom { get; private set; } = "#FF6A79E6";
        public static string ColorPrimaryText { get; private set; } = "#FF0A0E1A";
        public static string ColorPrimaryBorderHover { get; private set; } = "#33FFFFFF";
        public static string ColorDlRowName { get; private set; } = "#FF2A3040";
        public static string ColorDlSub { get; private set; } = "#FF707A8E";
        public static string ColorDlGetBackground { get; private set; } = "#1793A7FF";
        public static string ColorDlGetBackgroundHover { get; private set; } = "#2E93A7FF";
        public static string ColorDlGetBorder { get; private set; } = "#4293A7FF";
        public static string ColorDlGetBorderHover { get; private set; } = "#7393A7FF";
        public static string ColorDlGetText { get; private set; } = "#FFDBE3FF";
        public static string ColorDlGetTextHover { get; private set; } = "#FFF2F6FF";
        public static string ColorDlPillActive { get; private set; } = "#1C93A7FF";
        public static string ColorDlPillActiveBorder { get; private set; } = "#4793A7FF";
        public static string ColorDlPillActiveText { get; private set; } = "#FFF2F5FF";
        public static string ColorDlPillHover { get; private set; } = "#0B000000";
        public static string ColorDlFilterBackground { get; private set; } = "#06000000";
        public static string ColorDlFilterBorder { get; private set; } = "#0E000000";
        public static string ColorDlResIconTop { get; private set; } = "#2E93A7FF";
        public static string ColorDlResIconBottom { get; private set; } = "#0B93A7FF";
        public static string ColorDlTagBackground { get; private set; } = "#09000000";
        public static string ColorDlTagBorder { get; private set; } = "#09000000";
        public static string ColorDlTagText { get; private set; } = "#FF7A8498";
        public static string ColorDlTagSourceBackground { get; private set; } = "#1293A7FF";
        public static string ColorDlTagSourceBorder { get; private set; } = "#2E93A7FF";
        public static string ColorDlTagSourceText { get; private set; } = "#FF9FB0FF";
        public static string ColorDlEmptyIconBackground { get; private set; } = "#1493A7FF";
        public static string ColorDlEmptyIconBorder { get; private set; } = "#2993A7FF";
        public static string ColorDlHint { get; private set; } = "#FF707A8E";
        public static string ColorDlSelectText { get; private set; } = "#FF4E586C";
        public static string ColorDlSelectArrow { get; private set; } = "#FF707A8E";
        public static string ColorDlTasksActiveBackground { get; private set; } = "#1A93A7FF";
        public static string ColorDlTasksActiveBorder { get; private set; } = "#4D93A7FF";
        public static string ColorDlTasksActiveText { get; private set; } = "#FFE6ECFA";
        public static string ColorDlBadgePopBackground { get; private set; } = "#2E93A7FF";
        public static string ColorDlBadgePopBorder { get; private set; } = "#4D93A7FF";
        public static string ColorDlBadgePopText { get; private set; } = "#FFCFD9FF";
        public static string ColorDrawerBackground { get; private set; } = "#FAFFFFFF";
        public static string ColorDrawerBorder { get; private set; } = "#13000000";
        public static string ColorDrawerScrim { get; private set; } = "#66000000";
        public static string ColorTaskBackground { get; private set; } = "#06000000";
        public static string ColorTaskTrack { get; private set; } = "#12000000";
        public static string ColorTaskProgressStart { get; private set; } = "#FF7C8DF2";
        public static string ColorTaskProgressEnd { get; private set; } = "#FF93A7FF";
        public static string ColorToastBackground { get; private set; } = "#F9FFFFFF";
        public static string ColorToastBorder { get; private set; } = "#17000000";
        public static string ColorDialogScrim { get; private set; } = "#66000000";

        public const string ThemeLightValue = "light";
        public const string ThemeDarkValue = "dark";

        // 初始值为浅色快照，必须在所有 Color 属性之后声明
        private static readonly Dictionary<string, string> LightValues = SnapshotOf(typeof(ThemeTokens));

        public static string CurrentTheme { get; private set; } = ThemeLightValue;

        public static bool SetTheme(string theme)
        {
            if (theme != ThemeLightValue && theme != ThemeDarkValue)
            {
                return false;
            }

            if (CurrentTheme == theme)
            {
                return true;
            }

            Dictionary<string, string> source = theme == ThemeDarkValue
                ? SnapshotOf(typeof(ClassicDarkTokens))
                : LightValues;
            ApplyValues(source);
            CurrentTheme = theme;

            var handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }

            return true;
        }

        private static Dictionary<string, string> SnapshotOf(Type type)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;

            FieldInfo[] fields = type.GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].FieldType == typeof(string) && fields[i].Name.StartsWith("Color", StringComparison.Ordinal))
                {
                    values[fields[i].Name] = (string)fields[i].GetValue(null);
                }
            }

            PropertyInfo[] properties = type.GetProperties(flags);
            for (int i = 0; i < properties.Length; i++)
            {
                if (properties[i].PropertyType == typeof(string)
                    && properties[i].Name.StartsWith("Color", StringComparison.Ordinal)
                    && properties[i].CanRead)
                {
                    values[properties[i].Name] = (string)properties[i].GetValue(null, null);
                }
            }

            return values;
        }

        private static void ApplyValues(Dictionary<string, string> values)
        {
            Type self = typeof(ThemeTokens);
            foreach (KeyValuePair<string, string> pair in values)
            {
                PropertyInfo property = self.GetProperty(pair.Key, BindingFlags.Public | BindingFlags.Static);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(null, pair.Value, null);
                }
            }
        }

        public const double CornerRadiusAccount = 14;
        public const double CornerRadiusVersionBox = 14;
        public const double CornerRadiusPlay = 12;
        public const double CornerRadiusGhostButton = 11;
        public const double CornerRadiusNewsCard = 16;
        public const double CornerRadiusAccountSkin = 9;
        public const double CornerRadiusVersionIcon = 8;
        public const double CornerRadiusMenu = 12;
        public const double CornerRadiusFullPill = 999;

        public const double SizeTabPadding = 17;
        public const double SizeAccountMore = 27;
        public const double SizeVersionIcon = 30;
        public const double SizeVersionGear = 24;
        public const double SizeListHeadSearch = 27;
        public const double SizeAccountSkin = 38;
        public const double SizeDockButton = 36;
        public const double SizeDockIconDesign = 16;
        public const double SizeWindowControl = 30;

        public const double DurationPanelSeconds = 0.3;
        public const double DurationTabPillSeconds = 0.45;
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
