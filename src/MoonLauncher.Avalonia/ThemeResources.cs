using System;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using MoonLauncher.Avalonia.Services.Motion;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia
{
    internal static class ThemeResources
    {
        public static ResourceDictionary Create()
        {
            var r = new ResourceDictionary();
            Apply(r, true);
            return r;
        }

        public static void Apply(IResourceDictionary r, bool includeStatic)
        {
            bool isDark = ThemeTokens.CurrentTheme == ThemeTokens.ThemeDarkValue;

            AddBrush(r, "Brush.Transparent", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.Canvas", ThemeTokens.ColorBackground);
            AddBrush(r, "Brush.Background", ThemeTokens.ColorBackground);
            AddBrush(r, "Brush.Sidebar", ThemeTokens.ColorSidebar);
            AddBrush(r, "Brush.Surface", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.SurfaceSubtle", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.Card", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.ControlHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.ControlHoverTransparent", ThemeTokens.ColorControlHoverTransparent);
            AddBrush(r, "Brush.ControlPressed", ThemeTokens.ColorControlPressed);
            AddBrush(r, "Brush.CardHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.Elevated", ThemeTokens.ColorElevated);
            AddBrush(r, "Brush.Dialog", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.Scrim", ThemeTokens.ColorScrim);
            AddBrush(r, "Brush.LogBackground", ThemeTokens.ColorLogBackground);
            AddBrush(r, "Brush.LogText", ThemeTokens.ColorLogText);

            AddBrush(r, "Brush.Border", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.BorderTransparent", ThemeTokens.ColorBorderTransparent);
            AddBrush(r, "Brush.ControlBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.Line", ThemeTokens.ColorLine);
            AddBrush(r, "Brush.LineSoft", ThemeTokens.ColorLine);
            AddBrush(r, "Brush.LineStrong", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.ControlTrack", ThemeTokens.ColorSwitchTrack);

            AddBrush(r, "Brush.TextPrimary", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.TextSecondary", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.TextTertiary", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.TextDisabled", ThemeTokens.ColorTextDisabled);
            AddBrush(r, "Brush.TextDim", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.TextFaint", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.TextMuted", ThemeTokens.ColorTextTertiary);

            AddBrush(r, "Brush.Accent", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.AccentHover", ThemeTokens.ColorAccentHover);
            AddBrush(r, "Brush.AccentPressed", ThemeTokens.ColorAccentPressed);
            AddBrush(r, "Brush.AccentSoft", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.AccentSoft2", ThemeTokens.ColorAccentSoft2);
            AddBrush(r, "Brush.AccentText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.AccentBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.AccentForeground", ThemeTokens.ColorOnAccent);
            AddBrush(r, "Brush.AccentButton", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.Selection", ThemeTokens.ColorSelection);
            AddBrush(r, "Brush.FocusHalo", ThemeTokens.ColorFocusHalo);
            AddBrush(r, "Brush.InputFocusHalo", ThemeTokens.ColorInputFocusHalo);

            AddBrush(r, "Brush.Success", ThemeTokens.ColorSuccess);
            AddBrush(r, "Brush.Warning", ThemeTokens.ColorWarning);
            AddBrush(r, "Brush.Danger", ThemeTokens.ColorDanger);
            AddBrush(r, "Brush.DangerHover", ThemeTokens.ColorDangerHover);
            AddBrush(r, "Brush.DangerTransparent", ThemeTokens.ColorDangerTransparent);
            AddBrush(r, "Brush.TypeBadgeReleaseBackground", ThemeTokens.ColorTypeBadgeReleaseBackground);
            AddBrush(r, "Brush.TypeBadgeBetaBackground", ThemeTokens.ColorTypeBadgeBetaBackground);
            AddBrush(r, "Brush.TypeBadgeAlphaBackground", ThemeTokens.ColorTypeBadgeAlphaBackground);

            AddBrush(r, "Brush.ScrollBar", ThemeTokens.ColorScrollBar);
            AddBrush(r, "Brush.ScrollBarHover", ThemeTokens.ColorScrollBarHover);
            AddBrush(r, "Brush.AvatarBackground", ThemeTokens.ColorAvatarBackground);
            AddBrush(r, "Brush.AccountAvatarOffline", ThemeTokens.ColorAccountOffline);
            AddBrush(r, "Brush.AccountAvatarMicrosoft", ThemeTokens.ColorAccountMicrosoft);
            AddBrush(r, "Brush.AccountAvatarYggdrasil", ThemeTokens.ColorAccountYggdrasil);

            AddBrush(r, "Brush.SwitchTrack", ThemeTokens.ColorSwitchTrack);
            AddBrush(r, "Brush.SwitchTrackChecked", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.SwitchBorderChecked", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.SwitchThumb", ThemeTokens.ColorSwitchThumb);
            AddBrush(r, "Brush.SwitchThumbChecked", ThemeTokens.ColorOnAccent);
            AddBrush(r, "Brush.SliderTrack", ThemeTokens.ColorSwitchTrack);
            AddBrush(r, "Brush.SliderFill", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.SliderThumb", ThemeTokens.ColorSurface);

            AddBrush(r, "Brush.NoteBackground", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.NoteBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.NoteText", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.NoteStrong", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.NoteWarnBackground", ThemeTokens.ColorNoteWarnBackground);
            AddBrush(r, "Brush.NoteWarnBorder", ThemeTokens.ColorNoteWarnBorder);
            AddBrush(r, "Brush.NoteWarnText", ThemeTokens.ColorNoteWarnText);
            AddBrush(r, "Brush.NoteWarnIcon", ThemeTokens.ColorWarning);

            AddBrush(r, "Brush.Moon", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.TopBarBackgroundStart", ThemeTokens.ColorSidebar);
            AddBrush(r, "Brush.TopBarBackgroundEnd", ThemeTokens.ColorSidebar);
            AddBrush(r, "Brush.TopBarBackgroundCompact", ThemeTokens.ColorSidebar);
            AddBrush(r, "Brush.TopBarHighlight", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.TopBarLine", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BackgroundWash", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BackgroundGlowPrimary", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BackgroundGlowSecondary", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BackgroundGlowTop", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BackgroundGlowLeft", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BackgroundGlowRight", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BrandGlow", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BrandName", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.VersionBadgeText", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.VersionBadgeBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.VersionBadgeBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.VersionBadgeTextBright", ThemeTokens.ColorOnAccent);
            AddBrush(r, "Brush.TabBar", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.TabBarBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.TabPill", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.TabPillBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.TabTextActive", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.SearchBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.SearchHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.SearchFocus", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.SearchFocusBorder", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.SearchPlaceholder", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.SearchKbdBackground", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.KeyboardBackground", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.WindowControlHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.WindowControlActive", ThemeTokens.ColorControlPressed);

            AddBrush(r, "Brush.PlayButton", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.PlayButtonHover", ThemeTokens.ColorAccentHover);
            AddBrush(r, "Brush.PlayShadow", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.BtnPrimary", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.BtnPrimaryHover", ThemeTokens.ColorAccentHover);
            AddBrush(r, "Brush.BtnPrimaryText", ThemeTokens.ColorOnAccent);
            AddBrush(r, "Brush.BtnPrimaryBorder", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.BtnPrimaryBorderHover", ThemeTokens.ColorAccentHover);
            AddBrush(r, "Brush.PrimaryBorder", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.PrimaryPressedText", ThemeTokens.ColorOnAccent);

            AddBrush(r, "Brush.AccountCard", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.AccountSkinFrame", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.AccountName", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.AccountDot", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.AccountStatus", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.AccountMenuBorder", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.AccountMenuHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.AccountOptionBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.AccountOptionHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.AccountCurrentText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.AccountAvatarText", ThemeTokens.ColorOnAccent);
            AddBrush(r, "Brush.MenuText", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.MenuItemHover", ThemeTokens.ColorControlHover);

            AddBrush(r, "Brush.VersionBox", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.VersionCardBackground", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.VersionCardBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.VersionRowHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.VersionActiveRow", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.VersionRowActiveBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.VerName", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.VerNameActive", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.VerSub", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.VerSubActive", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.VersionIconFabric", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.VersionIconForge", "#FFD1782A");
            AddBrush(r, "Brush.VersionIconNeoForge", "#FF2F9F72");
            AddBrush(r, "Brush.VersionIconVanilla", "#FF6B7488");
            AddBrush(r, "Brush.VersionIconOptiFine", "#FFC9A423");
            AddBrush(r, "Brush.VersionIconTextShadow", ThemeTokens.ColorTransparent);

            AddBrush(r, "Brush.GhostBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.GhostBackgroundHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.GhostBorderHover", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.CardSurface", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.CardSurfaceHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.CardBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.CardBorderStrong", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.FieldBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.FieldBackgroundHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.FieldBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.FieldBorderFocus", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.FieldPlaceholder", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.WidgetBackground", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.WidgetBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.NewsTitleText", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.NewsRule", ThemeTokens.ColorLine);
            AddBrush(r, "Brush.ListHeadBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.ListHeadHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.ListHeadFocus", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.ListHeadFocusBorder", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.ListHeadPlaceholder", ThemeTokens.ColorTextTertiary);

            AddBrush(r, "Brush.DlRail", ThemeTokens.ColorSidebar);
            AddBrush(r, "Brush.DlRailTop", ThemeTokens.ColorSidebar);
            AddBrush(r, "Brush.DlListbox", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.DlRowHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.DlTitle", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.DlRowName", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.DlSub", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.DlHint", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.DlSelectText", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.DlBadge", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.DlBadgeBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.DlBadgeBorderHover", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.DlBadgeText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.DlBadgeTextHover", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.DlGet", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlGetBackgroundHover", ThemeTokens.ColorAccentSoft2);
            AddBrush(r, "Brush.DlGetBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.DlGetBorderHover", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.DlGetText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.DlGetTextHover", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.DlPillActive", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlPillActiveBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.DlPillActiveText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.DlPillHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.DlFilterBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.DlFilterBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.DlResIcon", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.DlTagBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.DlTagBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.DlTagText", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.DlTagSourceBackground", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlTagSourceBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.DlTagSourceText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.DlEmptyIconBackground", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlEmptyIconBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.DlTasksActive", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlTasksActiveBackground", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlTasksActiveBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.DlTasksActiveText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.DlBadgePop", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.DlBadgePopBackground", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.DlBadgePopBorder", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.DlBadgePopText", ThemeTokens.ColorOnAccent);
            AddBrush(r, "Brush.DlLoaderBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.DlLoaderBackgroundHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.DlLoaderActive", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlLoaderActiveBorder", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.DlTargetBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.DlFactBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.DlNoteBackground", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.DlNoteBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.MrLogBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.MirrorTagBackground", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.MirrorTagBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.MirrorTagText", ThemeTokens.ColorAccentText);

            AddBrush(r, "Brush.SegActive", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.SegActiveText", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.RangeValue", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.SaveIdleDot", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.SaveDone", ThemeTokens.ColorSuccess);
            AddBrush(r, "Brush.SaveDoneDot", ThemeTokens.ColorSuccess);

            AddBrush(r, "Brush.DrawerBackground", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.DrawerBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.DrawerScrim", ThemeTokens.ColorScrim);
            AddBrush(r, "Brush.DialogScrim", ThemeTokens.ColorScrim);
            AddBrush(r, "Brush.ScrimStrong", ThemeTokens.ColorScrim);
            AddBrush(r, "Brush.TaskBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.TaskTrack", ThemeTokens.ColorSwitchTrack);
            AddBrush(r, "Brush.TaskProgress", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.ToastBackground", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.ToastBorder", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.ToastWarn", ThemeTokens.ColorWarning);
            AddBrush(r, "Brush.NoBlurTopbar", ThemeTokens.ColorSidebar);
            AddBrush(r, "Brush.NoBlurDialog", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.NoBlurDrawer", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.NoBlurToast", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.NoBlurBackground", ThemeTokens.ColorBackground);

            AddBrush(r, "Brush.DockBackground", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.DockBackgroundHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.DockBorderHover", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.DockIconHover", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.WindowShadow", ThemeTokens.ColorWindowShadow);
            AddBrush(r, "Brush.PopupShadow", ThemeTokens.ColorPopupShadow);
            AddBrush(r, "Brush.DrawerShadow", ThemeTokens.ColorDrawerShadow);
            AddBrush(r, "Brush.DockShadow", ThemeTokens.ColorPopupShadow);
            AddBrush(r, "Brush.AccentLineTransparent", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.AccentLineSoft", ThemeTokens.ColorLine);
            AddBrush(r, "Brush.AccentLineStrong", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.RoomPickHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.RoomState", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.RoomText", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.ConnectionLog", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.NetworkBar", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.NetworkTabText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.PlaceholderBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.PlaceholderText", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.PlaceholderTag", ThemeTokens.ColorTextTertiary);

            AddMultiplayerResources(r, includeStatic);

            if (includeStatic)
            {
                r["TextControlBorderBrushFocused"] = new SolidColorBrush(Colors.Transparent);
                r["TextControlBorderBrushPointerOver"] = new SolidColorBrush(Colors.Transparent);
                r["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
                r["TextControlBackground"] = new SolidColorBrush(Colors.Transparent);
                r["TextControlBackgroundPointerOver"] = new SolidColorBrush(Colors.Transparent);
                r["TextControlBackgroundFocused"] = new SolidColorBrush(Colors.Transparent);
                r["SliderTrackFill"] = new SolidColorBrush(Colors.Transparent);
                r["SliderTrackFillPointerOver"] = new SolidColorBrush(Colors.Transparent);
                r["SliderTrackValueFill"] = new SolidColorBrush(Colors.Transparent);
                r["SliderTrackValueFillPointerOver"] = new SolidColorBrush(Colors.Transparent);
            }

            AddBrush(r, "ComboBoxDropDownBackground", ThemeTokens.ColorDialog);
            AddBrush(r, "ComboBoxDropDownBorderBrush", ThemeTokens.ColorLineStrong);
            AddBrush(r, "ComboBoxItemBackground", ThemeTokens.ColorTransparent);
            AddBrush(r, "ComboBoxItemBackgroundPointerOver", ThemeTokens.ColorControlHover);
            AddBrush(r, "ComboBoxItemBackgroundSelected", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "ComboBoxItemBackgroundSelectedPointerOver", ThemeTokens.ColorAccentSoft2);
            AddBrush(r, "ComboBoxItemForeground", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "ComboBoxItemForegroundPointerOver", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "ComboBoxItemForegroundSelected", ThemeTokens.ColorAccentText);

            AddBrush(r, "MenuFlyoutPresenterBackground", ThemeTokens.ColorDialog);
            AddBrush(r, "MenuFlyoutPresenterBorderBrush", ThemeTokens.ColorLineStrong);
            AddBrush(r, "MenuFlyoutItemBackground", ThemeTokens.ColorTransparent);
            AddBrush(r, "MenuFlyoutItemForeground", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "MenuFlyoutItemBackgroundPointerOver", ThemeTokens.ColorControlHover);
            AddBrush(r, "MenuFlyoutItemForegroundPointerOver", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "MenuFlyoutItemBackgroundPressed", ThemeTokens.ColorControlPressed);
            AddBrush(r, "MenuFlyoutItemForegroundPressed", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "MenuFlyoutItemBackgroundDisabled", ThemeTokens.ColorTransparent);
            AddBrush(r, "MenuFlyoutItemForegroundDisabled", ThemeTokens.ColorTextDisabled);
            AddBrush(r, "MenuFlyoutSubItemChevron", ThemeTokens.ColorTextSecondary);

            BoxShadows popupShadow = isDark
                ? Shadows(Child(0, 10, 28, 0, "#7A000000", false), Child(0, 2, 6, 0, "#40000000", false))
                : Shadows(Child(0, 8, 24, 0, "#1F0F172A", false), Child(0, 2, 6, 0, "#120F172A", false));
            BoxShadows dialogShadow = isDark
                ? Shadows(Child(0, 18, 48, 0, "#99000000", false), Child(0, 4, 12, 0, "#4D000000", false))
                : Shadows(Child(0, 16, 40, 0, "#290F172A", false), Child(0, 4, 10, 0, "#140F172A", false));
            BoxShadows drawerShadow = isDark
                ? Shadows(Child(-12, 0, 32, 0, "#73000000", false))
                : Shadows(Child(-10, 0, 28, 0, "#1F0F172A", false));
            BoxShadows focusRing = Shadows(Child(0, 0, 0, 2, ThemeTokens.ColorFocusHalo, false));
            BoxShadows focusInset = Shadows(Child(0, 0, 0, 2, ThemeTokens.ColorFocusHalo, true));

            SetIfChanged(r, "Shadow.Popup", popupShadow);
            SetIfChanged(r, "Shadow.Dialog", dialogShadow);
            SetIfChanged(r, "Shadow.Drawer", drawerShadow);
            SetIfChanged(r, "Shadow.Focus", focusRing);
            SetIfChanged(r, "Shadow.FocusOuter", focusRing);
            SetIfChanged(r, "Shadow.FocusStrong", focusRing);
            SetIfChanged(r, "Shadow.FocusInset", focusInset);
            SetIfChanged(r, "Shadow.FieldFocus", focusRing);
            SetIfChanged(r, "Shadow.SearchFocus", focusRing);
            SetIfChanged(r, "Shadow.VersionFocus", focusRing);
            SetIfChanged(r, "Shadow.DockFocus", focusRing);
            SetIfChanged(r, "Shadow.AccountMenu", popupShadow);
            SetIfChanged(r, "Shadow.Dock", popupShadow);

            SetIfChanged(r, "CornerRadius.Widget", new CornerRadius(ThemeTokens.EffectiveCornerRadiusWidget));

            if (!includeStatic)
            {
                return;
            }

            BoxShadows none = Shadows(Child(0, 0, 0, 0, ThemeTokens.ColorTransparent, false));
            r["Shadow.None"] = none;
            r["Shadow.TopBar"] = none;
            r["Shadow.Tabs"] = none;
            r["Shadow.TabPill"] = none;
            r["Shadow.Search"] = none;
            r["Shadow.Play"] = none;
            r["Shadow.PlayHover"] = none;
            r["Shadow.BtnPrimary"] = none;
            r["Shadow.AccountCard"] = none;
            r["Shadow.AccountSkin"] = none;
            r["Shadow.VersionIcon"] = none;
            r["Shadow.VersionActive"] = none;
            r["Shadow.NewsCard"] = none;
            r["Shadow.SecondaryHover"] = none;
            r["Shadow.CardHover"] = none;
            r["Shadow.DlRail"] = none;
            r["Shadow.DlBadge"] = none;
            r["Shadow.DlFilter"] = none;
            r["Shadow.DlPillActive"] = none;

            r["Ease.Out"] = new SplineEasing(
                ThemeTokens.EaseControlX1,
                ThemeTokens.EaseControlY1,
                ThemeTokens.EaseControlX2,
                ThemeTokens.EaseControlY2);
            r["Ease.Spring"] = new PhysicsSpringEasing(
                ThemeTokens.SpringResponseStandardSeconds,
                ThemeTokens.SpringDampingStandard);
            r["Ease.SpringPress"] = new PhysicsSpringEasing(
                ThemeTokens.SpringResponsePressSeconds,
                ThemeTokens.SpringDampingPress);
            r["Ease.SpringPage"] = new PhysicsSpringEasing(
                ThemeTokens.SpringResponsePageSeconds,
                ThemeTokens.SpringDampingPage);
            r["Duration.Micro"] = TimeSpan.FromSeconds(ThemeTokens.DurationMicroSeconds);
            r["Duration.Color"] = TimeSpan.FromSeconds(ThemeTokens.DurationColorSeconds);
            r["Duration.Press"] = TimeSpan.FromSeconds(ThemeTokens.DurationPressSeconds);
            r["Duration.Control"] = TimeSpan.FromSeconds(ThemeTokens.DurationControlSeconds);
            r["Duration.Feedback"] = TimeSpan.FromSeconds(ThemeTokens.DurationFeedbackSeconds);
            r["Duration.Dialog"] = TimeSpan.FromSeconds(ThemeTokens.DurationDialogSeconds);
            r["Duration.DialogExit"] = TimeSpan.FromSeconds(ThemeTokens.DurationDialogExitSeconds);
            r["Duration.Drawer"] = TimeSpan.FromSeconds(ThemeTokens.DurationDrawerSeconds);
            r["Duration.PageExit"] = TimeSpan.FromSeconds(ThemeTokens.DurationPageExitSeconds);
            r["Duration.PageEnter"] = TimeSpan.FromSeconds(ThemeTokens.DurationTransitionSeconds);
            r["Duration.TabPill"] = TimeSpan.FromSeconds(ThemeTokens.DurationTabPillSeconds);
            r["Duration.Sidebar"] = TimeSpan.FromSeconds(ThemeTokens.DurationSearchWidthSeconds);
            r["Duration.Menu"] = TimeSpan.FromSeconds(ThemeTokens.DurationMenuSeconds);
            r["Duration.Gear"] = TimeSpan.FromSeconds(ThemeTokens.DurationGearSeconds);
            r["Duration.Panel"] = TimeSpan.FromSeconds(ThemeTokens.DurationPanelSeconds);

            r["FontFamily.Default"] = new FontFamily("PingFang SC, Microsoft YaHei UI, Segoe UI, Helvetica Neue, sans-serif");
            r["FontFamily.Mono"] = new FontFamily("SF Mono, Menlo, Consolas, monospace");

            r["FontSize.Title"] = ThemeTokens.FontSizeTitle;
            r["FontSize.SectionTitle"] = ThemeTokens.FontSizeSectionTitle;
            r["FontSize.CardTitle"] = ThemeTokens.FontSizeCardTitle;
            r["FontSize.Body"] = ThemeTokens.FontSizeBody;
            r["FontSize.Control"] = ThemeTokens.FontSizeControl;
            r["FontSize.Caption"] = ThemeTokens.FontSizeCaption;
            r["FontSize.Small"] = ThemeTokens.FontSizeSmall;
            r["FontSize.Micro"] = ThemeTokens.FontSizeMicro;
            r["FontSize.Brand"] = ThemeTokens.FontSizeBrand;
            r["FontSize.Tab"] = 13.0;
            r["FontSize.Search"] = 12.5;
            r["FontSize.AccountName"] = ThemeTokens.FontSizeAccountName;
            r["FontSize.AccountType"] = 11.5;
            r["FontSize.ListHeadTitle"] = 12.0;
            r["FontSize.VerName"] = 13.0;
            r["FontSize.VerSub"] = 11.5;

            AddThickness(r, "Thickness.Page", ThemeTokens.SpacingPage, ThemeTokens.SpacingPage, ThemeTokens.SpacingPage, ThemeTokens.SpacingPage);
            AddThickness(r, "Thickness.BlockBottom", 0, 0, 0, ThemeTokens.SpacingBlock);
            AddThickness(r, "Thickness.FieldBottom", 0, 0, 0, ThemeTokens.SpacingItem);
            AddThickness(r, "Thickness.CaptionBottom", 0, 0, 0, ThemeTokens.SpacingCaption);
            AddThickness(r, "Thickness.ItemLeft", ThemeTokens.SpacingItem, 0, 0, 0);
            AddThickness(r, "Thickness.ItemRight", 0, 0, ThemeTokens.SpacingItem, 0);
            AddThickness(r, "Thickness.PageLeft", ThemeTokens.SpacingPage, 0, 0, 0);
            AddThickness(r, "Thickness.PageRight", 0, 0, ThemeTokens.SpacingPage, 0);
            AddThickness(r, "Thickness.Card", ThemeTokens.SpacingCard, ThemeTokens.SpacingCard, ThemeTokens.SpacingCard, ThemeTokens.SpacingCard);
            AddThickness(r, "Thickness.Nested", ThemeTokens.SpacingNested, ThemeTokens.SpacingNested, ThemeTokens.SpacingNested, ThemeTokens.SpacingNested);
            AddThickness(r, "Thickness.Button", ThemeTokens.SpacingButtonHorizontal, ThemeTokens.SpacingButtonVertical, ThemeTokens.SpacingButtonHorizontal, ThemeTokens.SpacingButtonVertical);
            AddThickness(r, "Thickness.SmallButton", ThemeTokens.SpacingSmallButtonHorizontal, ThemeTokens.SpacingSmallButtonVertical, ThemeTokens.SpacingSmallButtonHorizontal, ThemeTokens.SpacingSmallButtonVertical);
            AddThickness(r, "Thickness.Control", ThemeTokens.SpacingControl, 6, ThemeTokens.SpacingControl, 6);
            AddThickness(r, "Thickness.Toast", ThemeTokens.SpacingToastHorizontal, ThemeTokens.SpacingToastVertical, ThemeTokens.SpacingToastHorizontal, ThemeTokens.SpacingToastVertical);

            r["CornerRadius.Control"] = new CornerRadius(ThemeTokens.CornerRadiusControl);
            r["CornerRadius.Card"] = new CornerRadius(ThemeTokens.CornerRadiusCard);
            r["CornerRadius.Modal"] = new CornerRadius(ThemeTokens.CornerRadiusModal);
            r["CornerRadius.Nested"] = new CornerRadius(ThemeTokens.CornerRadiusNested);
            r["CornerRadius.Button"] = new CornerRadius(ThemeTokens.CornerRadiusButton);
            r["CornerRadius.IconButton"] = new CornerRadius(ThemeTokens.CornerRadiusIconButton);
            r["CornerRadius.Dock"] = new CornerRadius(ThemeTokens.CornerRadiusDock);
            r["CornerRadius.Pill"] = new CornerRadius(ThemeTokens.CornerRadiusPill);
            r["CornerRadius.Tabs"] = new CornerRadius(ThemeTokens.CornerRadiusTabs);
            r["CornerRadius.Tab"] = new CornerRadius(ThemeTokens.CornerRadiusTab);
            r["CornerRadius.Search"] = new CornerRadius(ThemeTokens.CornerRadiusSearch);
            r["CornerRadius.Badge"] = new CornerRadius(ThemeTokens.CornerRadiusBadge);
            r["CornerRadius.ListRow"] = new CornerRadius(ThemeTokens.CornerRadiusListRow);
            r["CornerRadius.Progress"] = new CornerRadius(ThemeTokens.CornerRadiusProgress);
            r["CornerRadius.Switch"] = new CornerRadius(ThemeTokens.CornerRadiusSwitch);
            r["CornerRadius.Toast"] = new CornerRadius(ThemeTokens.CornerRadiusToast);
            r["CornerRadius.NetworkBar"] = new CornerRadius(ThemeTokens.CornerRadiusNetworkBar);
            r["CornerRadius.NetworkTab"] = new CornerRadius(ThemeTokens.CornerRadiusNetworkTab);
            r["CornerRadius.Account"] = new CornerRadius(ThemeTokens.CornerRadiusAccount);
            r["CornerRadius.VersionBox"] = new CornerRadius(ThemeTokens.CornerRadiusVersionBox);
            r["CornerRadius.Play"] = new CornerRadius(ThemeTokens.CornerRadiusPlay);
            r["CornerRadius.GhostButton"] = new CornerRadius(ThemeTokens.CornerRadiusGhostButton);
            r["CornerRadius.NewsCard"] = new CornerRadius(ThemeTokens.CornerRadiusNewsCard);
            r["CornerRadius.AccountSkin"] = new CornerRadius(ThemeTokens.CornerRadiusAccountSkin);
            r["CornerRadius.VersionIcon"] = new CornerRadius(ThemeTokens.CornerRadiusVersionIcon);
            r["CornerRadius.Menu"] = new CornerRadius(ThemeTokens.CornerRadiusMenu);
            r["CornerRadius.FullPill"] = new CornerRadius(ThemeTokens.CornerRadiusFullPill);

            r["Size.Icon"] = ThemeTokens.SizeIcon;
            r["Size.Control"] = ThemeTokens.SizeControl;
            r["Size.ControlSmall"] = ThemeTokens.SizeControlSmall;
            r["Size.PrimaryButton"] = ThemeTokens.SizePrimaryButton;
            r["Size.IconButton"] = ThemeTokens.SizeIconButton;
            r["Size.TabWidth"] = ThemeTokens.SizeTabWidth;
            r["Size.TabHeight"] = ThemeTokens.SizeTabHeight;
            r["Size.SwitchWidth"] = ThemeTokens.SizeSwitchWidth;
            r["Size.SwitchHeight"] = ThemeTokens.SizeSwitchHeight;
            r["Size.SwitchThumb"] = ThemeTokens.SizeSwitchThumb;
            r["Size.Dock"] = ThemeTokens.SizeDock;
            r["Size.ListRow"] = ThemeTokens.SizeListRow;
            r["Size.ScrollBar"] = ThemeTokens.SizeScrollBar;
            r["Size.Progress"] = ThemeTokens.SizeProgress;
            r["Size.ToastMaxWidth"] = ThemeTokens.SizeToastMaxWidth;
            r["Size.TabPadding"] = ThemeTokens.SizeTabPadding;
            r["Size.AccountMore"] = ThemeTokens.SizeAccountMore;
            r["Size.VersionIcon"] = ThemeTokens.SizeVersionIcon;
            r["Size.VersionGear"] = ThemeTokens.SizeVersionGear;
            r["Size.ListHeadSearch"] = ThemeTokens.SizeListHeadSearch;
            r["Size.AccountSkin"] = ThemeTokens.SizeAccountSkin;
            r["Size.DockButton"] = ThemeTokens.SizeDockButton;
            r["Size.WindowControl"] = ThemeTokens.SizeWindowControl;

            IconResources.Add(r);
        }

        private static void AddMultiplayerResources(IResourceDictionary r, bool includeStatic)
        {
            BoxShadows focus = Shadows(Child(0, 0, 0, 2, ThemeTokens.ColorFocusHalo, false));

            AddBrush(r, "Brush.MpTitle", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.MpCard", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.MpCardBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.MpCardHeadTitle", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.MpCoreCard", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.MpCoreSkinSolid", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.MpCoreSkin", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.MpCoreName", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.MpAvatar", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.MpPresenceOnline", ThemeTokens.ColorSuccess);
            AddBrush(r, "Brush.MpPresenceIdle", ThemeTokens.ColorWarning);
            AddBrush(r, "Brush.MpOfflineName", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.MpFriendSub", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.MpNote", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.MpPickerBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.MpPickerHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.MpPickerHoverBorder", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.MpPickerCaption", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.MpSecondaryBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.MpSecondaryHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.MpSecondaryBorderHover", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.MpJoinInputBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.MpJoinInputHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.MpJoinInputFocus", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.MpJoinInputFocusBorder", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.MpFieldPlaceholder", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.MpLogBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.MpLogBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.MpLogText", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.MpLogMuted", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.MpLogButtonActiveBackground", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.MpLogButtonActiveBorder", ThemeTokens.ColorAccentBorder);
            AddBrush(r, "Brush.MpLogButtonActiveText", ThemeTokens.ColorAccentText);
            AddBrush(r, "Brush.MpNetBarHoverBackground", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.MpNetBarBorder", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.MpNetBarHoverBorder", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.MpNetBarLabel", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.MpNetBarHoverRow", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.MpEmptyCard", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.MpEmptyIcon", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.MpEmptyTagBackground", ThemeTokens.ColorSurfaceSubtle);
            AddBrush(r, "Brush.MpPickerIcon", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.MpCardRule", ThemeTokens.ColorLine);

            SetIfChanged(r, "Shadow.MpPrimaryFocus", focus);
            SetIfChanged(r, "Shadow.MpFieldFocus", focus);
            SetIfChanged(r, "Shadow.MpNetFocus", focus);

            if (!includeStatic)
            {
                return;
            }

            BoxShadows none = Shadows(Child(0, 0, 0, 0, ThemeTokens.ColorTransparent, false));
            r["Shadow.MpCard"] = none;
            r["Shadow.MpCoreSkin"] = none;
            r["Shadow.MpAvatar"] = none;
            r["Shadow.MpPresence"] = none;
            r["Shadow.MpRoomDot"] = none;
            r["Shadow.MpPickerInset"] = none;
            r["Shadow.MpPrimary"] = none;
            r["Shadow.MpPrimaryHover"] = none;
            r["Shadow.MpLog"] = none;
            r["Shadow.MpNetBar"] = none;
            r["Shadow.MpNetBarHover"] = none;
            r["Shadow.MpNetPill"] = none;
            r["Shadow.MpEmptyCard"] = none;
            r["Shadow.MpEmptyIcon"] = none;
        }

        private static BoxShadow Child(double x, double y, double blur, double spread, string color, bool inset)
        {
            return new BoxShadow
            {
                OffsetX = x,
                OffsetY = y,
                Blur = blur,
                Spread = spread,
                Color = Color.Parse(color),
                IsInset = inset,
            };
        }

        private static BoxShadows Shadows(params BoxShadow[] shadows)
        {
            if (shadows.Length == 0)
            {
                return default(BoxShadows);
            }

            var rest = new BoxShadow[shadows.Length - 1];
            Array.Copy(shadows, 1, rest, 0, rest.Length);
            return new BoxShadows(shadows[0], rest);
        }

        private static void AddBrush(IResourceDictionary r, string key, string token)
        {
            Color color = Color.Parse(token);
            object existing;
            if (r.TryGetValue(key, out existing) && existing is SolidColorBrush brush)
            {
                if (brush.Color != color)
                {
                    brush.Color = color;
                }

                return;
            }

            r[key] = new SolidColorBrush(color);
        }

        private static void SetIfChanged<T>(IResourceDictionary r, string key, T value)
        {
            object existing;
            if (r.TryGetValue(key, out existing) && Equals(existing, value))
            {
                return;
            }

            r[key] = value;
        }

        private static void AddThickness(IResourceDictionary r, string key, double left, double top, double right, double bottom)
        {
            r[key] = new Thickness(left, top, right, bottom);
        }
    }
}
