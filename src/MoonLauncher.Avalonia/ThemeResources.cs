using System;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia
{
    internal static class ThemeResources
    {
        public static ResourceDictionary Create()
        {
            var r = new ResourceDictionary();
            AddBrush(r, "Brush.Transparent", ThemeTokens.ColorTransparent);
            AddBrush(r, "Brush.Background", ThemeTokens.ColorBackground);
            AddBrush(r, "Brush.BackgroundGlowPrimary", ThemeTokens.ColorBackgroundGlowPrimary);
            AddBrush(r, "Brush.BackgroundGlowSecondary", ThemeTokens.ColorBackgroundGlowSecondary);
            AddBrush(r, "Brush.TopBarBackgroundStart", ThemeTokens.ColorTopBarBackgroundStart);
            AddBrush(r, "Brush.TopBarBackgroundEnd", ThemeTokens.ColorTopBarBackgroundEnd);
            AddBrush(r, "Brush.TopBarBackgroundCompact", ThemeTokens.ColorTopBarBackgroundCompact);
            AddBrush(r, "Brush.Surface", ThemeTokens.ColorSurface);
            AddBrush(r, "Brush.Card", ThemeTokens.ColorCard);
            AddBrush(r, "Brush.ControlHover", ThemeTokens.ColorControlHover);
            AddBrush(r, "Brush.CardHover", ThemeTokens.ColorCardHover);
            AddBrush(r, "Brush.Elevated", ThemeTokens.ColorElevated);
            AddBrush(r, "Brush.Dialog", ThemeTokens.ColorDialog);
            AddBrush(r, "Brush.Scrim", ThemeTokens.ColorScrim);
            AddBrush(r, "Brush.Border", ThemeTokens.ColorBorder);
            AddBrush(r, "Brush.ControlBorder", ThemeTokens.ColorControlBorder);
            AddBrush(r, "Brush.Line", ThemeTokens.ColorLine);
            AddBrush(r, "Brush.LineStrong", ThemeTokens.ColorLineStrong);
            AddBrush(r, "Brush.ControlTrack", ThemeTokens.ColorControlTrack);
            AddBrush(r, "Brush.TextPrimary", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.TextSecondary", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "Brush.TextTertiary", ThemeTokens.ColorTextTertiary);
            AddBrush(r, "Brush.TextDisabled", ThemeTokens.ColorTextDisabled);
            AddBrush(r, "Brush.Accent", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.AccentHover", ThemeTokens.ColorAccentHover);
            AddBrush(r, "Brush.AccentPressed", ThemeTokens.ColorAccentPressed);
            AddBrush(r, "Brush.AccentSoft", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.AccentSoft2", ThemeTokens.ColorAccentSoft2);
            AddBrush(r, "Brush.AccentForeground", ThemeTokens.ColorAccentForeground);
            AddBrush(r, "Brush.Danger", ThemeTokens.ColorDanger);
            AddBrush(r, "Brush.Success", ThemeTokens.ColorSuccess);
            AddBrush(r, "Brush.Warning", ThemeTokens.ColorWarning);
            AddBrush(r, "Brush.Selection", ThemeTokens.ColorSelection);
            AddBrush(r, "Brush.FocusHalo", ThemeTokens.ColorFocusHalo);
            AddBrush(r, "Brush.InputFocusHalo", ThemeTokens.ColorInputFocusHalo);
            AddBrush(r, "Brush.ScrollBar", ThemeTokens.ColorScrollBar);
            AddBrush(r, "Brush.ScrollBarHover", ThemeTokens.ColorScrollBarHover);
            AddBrush(r, "Brush.WindowShadow", ThemeTokens.ColorWindowShadow);
            AddBrush(r, "Brush.PopupShadow", ThemeTokens.ColorPopupShadow);
            AddBrush(r, "Brush.DrawerShadow", ThemeTokens.ColorDrawerShadow);
            AddBrush(r, "Brush.DockShadow", ThemeTokens.ColorDockShadow);
            AddBrush(r, "Brush.TopBarHighlight", ThemeTokens.ColorTopBarHighlight);
            AddBrush(r, "Brush.AccentLineTransparent", ThemeTokens.ColorAccentLineTransparent);
            AddBrush(r, "Brush.AccentLineSoft", ThemeTokens.ColorAccentLineSoft);
            AddBrush(r, "Brush.AccentLineStrong", ThemeTokens.ColorAccentLineStrong);
            AddBrush(r, "Brush.AccountSkinFrame", ThemeTokens.ColorAccountSkinFrame);
            AddBrush(r, "Brush.AccountName", ThemeTokens.ColorAccountNameText);
            AddBrush(r, "Brush.AccountDot", ThemeTokens.ColorAccountDot);
            AddBrush(r, "Brush.MenuText", ThemeTokens.ColorMenuText);
            AddBrush(r, "Brush.MenuItemHover", ThemeTokens.ColorMenuItemHover);
            AddBrush(r, "Brush.NewsDesc", ThemeTokens.ColorNewsDescText);
            AddBrush(r, "Brush.NewsButtonText", ThemeTokens.ColorNewsButtonText);
            AddBrush(r, "Brush.WidgetBackground", ThemeTokens.ColorWidgetBackground);
            AddBrush(r, "Brush.WidgetBorder", ThemeTokens.ColorWidgetBorder);            AddBrush(r, "Brush.DlRailTop", ThemeTokens.ColorDlRailTop);
            AddBrush(r, "Brush.DlTitle", ThemeTokens.ColorDlTitle);
            AddBrush(r, "Brush.DlBadgeText", ThemeTokens.ColorDlBadgeText);
            AddBrush(r, "Brush.DlBadgeTextHover", ThemeTokens.ColorDlBadgeTextHover);
            AddBrush(r, "Brush.DlLoaderBackground", ThemeTokens.ColorDlLoaderBackground);
            AddBrush(r, "Brush.DlLoaderBackgroundHover", ThemeTokens.ColorDlLoaderBackgroundHover);
            AddBrush(r, "Brush.DlLoaderActive", ThemeTokens.ColorDlLoaderActive);
            AddBrush(r, "Brush.DlLoaderActiveBorder", ThemeTokens.ColorDlLoaderActiveBorder);
            AddBrush(r, "Brush.DlTargetBackground", ThemeTokens.ColorDlTargetBackground);
            AddBrush(r, "Brush.DlFactBackground", ThemeTokens.ColorDlFactBackground);
            AddBrush(r, "Brush.DlNoteBackground", ThemeTokens.ColorDlNoteBackground);
            AddBrush(r, "Brush.DlNoteBorder", ThemeTokens.ColorDlNoteBorder);
            AddBrush(r, "Brush.MrLogBackground", ThemeTokens.ColorMrLogBackground);
            AddBrush(r, "Brush.AccountOptionBackground", ThemeTokens.ColorAccountOptionBackground);
            AddBrush(r, "Brush.AccountOptionHover", ThemeTokens.ColorAccountOptionHover);
            AddBrush(r, "Brush.AccountCurrentText", ThemeTokens.ColorAccountCurrentText);
            AddBrush(r, "Brush.AccountAvatarText", ThemeTokens.ColorAccountAvatarText);
            AddBrush(r, "Brush.MirrorTagBackground", ThemeTokens.ColorMirrorTagBackground);
            AddBrush(r, "Brush.MirrorTagBorder", ThemeTokens.ColorMirrorTagBorder);
            AddBrush(r, "Brush.MirrorTagText", ThemeTokens.ColorMirrorTagText);
            AddBrush(r, "Brush.NoteStrong", ThemeTokens.ColorNoteStrong);
            AddBrush(r, "Brush.ToastWarn", ThemeTokens.ColorToastWarn);
            AddBrush(r, "Brush.NoBlurTopbar", ThemeTokens.ColorNoBlurTopbar);
            AddBrush(r, "Brush.NoBlurDialog", ThemeTokens.ColorNoBlurDialog);
            AddBrush(r, "Brush.NoBlurDrawer", ThemeTokens.ColorNoBlurDrawer);
            AddBrush(r, "Brush.NoBlurToast", ThemeTokens.ColorNoBlurToast);
            AddLinear(r, "Brush.AccountAvatarOffline", ThemeTokens.ColorAccountOfflineTop, ThemeTokens.ColorAccountOfflineBottom, 0, 0, 0, 1);
            AddLinear(r, "Brush.AccountAvatarMicrosoft", ThemeTokens.ColorAccountMicrosoftTop, ThemeTokens.ColorAccountMicrosoftBottom, 0, 0, 0, 1);
            AddLinear(r, "Brush.AccountAvatarYggdrasil", ThemeTokens.ColorAccountYggdrasilTop, ThemeTokens.ColorAccountYggdrasilBottom, 0, 0, 0, 1);
            AddBrush(r, "Brush.BtnPrimaryText", ThemeTokens.ColorPrimaryText);
            AddBrush(r, "Brush.BtnPrimaryBorder", ThemeTokens.ColorPrimaryBorder);
            AddBrush(r, "Brush.BtnPrimaryBorderHover", ThemeTokens.ColorPrimaryBorderHover);
            AddLinear(r, "Brush.BtnPrimary", ThemeTokens.ColorPrimaryTop, ThemeTokens.ColorPrimaryMid, ThemeTokens.ColorPrimaryBottom, 0.52);
            AddLinear(r, "Brush.BtnPrimaryHover", "#FF9FB0FF", "#FF8798F8", "#FF7A88EC", 0.52);
            AddBrush(r, "Brush.DlBadgeBorderHover", ThemeTokens.ColorDlBadgeBorderHover);
            AddBrush(r, "Brush.DlGetBackgroundHover", ThemeTokens.ColorDlGetBackgroundHover);
            AddBrush(r, "Brush.DlGetBorderHover", ThemeTokens.ColorDlGetBorderHover);
            AddBrush(r, "Brush.DlGetTextHover", ThemeTokens.ColorDlGetTextHover);

            AddBrush(r, "Brush.DlBadgeBorder", ThemeTokens.ColorDlBadgeBorder);
            AddBrush(r, "Brush.DlRowName", ThemeTokens.ColorDlRowName);
            AddBrush(r, "Brush.DlSub", ThemeTokens.ColorDlSub);
            AddBrush(r, "Brush.DlGetBorder", ThemeTokens.ColorDlGetBorder);
            AddBrush(r, "Brush.DlGetText", ThemeTokens.ColorDlGetText);
            AddBrush(r, "Brush.DlPillActiveBorder", ThemeTokens.ColorDlPillActiveBorder);
            AddBrush(r, "Brush.DlPillActiveText", ThemeTokens.ColorDlPillActiveText);
            AddBrush(r, "Brush.DlPillHover", ThemeTokens.ColorDlPillHover);
            AddBrush(r, "Brush.DlFilterBorder", ThemeTokens.ColorDlFilterBorder);
            AddBrush(r, "Brush.DlRowHover", ThemeTokens.ColorDlRowHover);
            AddBrush(r, "Brush.DlTagBackground", ThemeTokens.ColorDlTagBackground);
            AddBrush(r, "Brush.DlTagBorder", ThemeTokens.ColorDlTagBorder);
            AddBrush(r, "Brush.DlTagText", ThemeTokens.ColorDlTagText);
            AddBrush(r, "Brush.DlTagSourceBackground", ThemeTokens.ColorDlTagSourceBackground);
            AddBrush(r, "Brush.DlTagSourceBorder", ThemeTokens.ColorDlTagSourceBorder);
            AddBrush(r, "Brush.DlTagSourceText", ThemeTokens.ColorDlTagSourceText);
            AddBrush(r, "Brush.DlEmptyIconBackground", ThemeTokens.ColorDlEmptyIconBackground);
            AddBrush(r, "Brush.DlEmptyIconBorder", ThemeTokens.ColorDlEmptyIconBorder);
            AddBrush(r, "Brush.DlHint", ThemeTokens.ColorDlHint);
            AddBrush(r, "Brush.DlSelectText", ThemeTokens.ColorDlSelectText);
            AddBrush(r, "Brush.DlTasksActiveBackground", ThemeTokens.ColorDlTasksActiveBackground);
            AddBrush(r, "Brush.DlTasksActiveBorder", ThemeTokens.ColorDlTasksActiveBorder);
            AddBrush(r, "Brush.DlTasksActiveText", ThemeTokens.ColorDlTasksActiveText);
            AddBrush(r, "Brush.DlBadgePopBackground", ThemeTokens.ColorDlBadgePopBackground);
            AddBrush(r, "Brush.DlBadgePopBorder", ThemeTokens.ColorDlBadgePopBorder);
            AddBrush(r, "Brush.DlBadgePopText", ThemeTokens.ColorDlBadgePopText);
            AddBrush(r, "Brush.DrawerBackground", ThemeTokens.ColorDrawerBackground);
            AddBrush(r, "Brush.DrawerBorder", ThemeTokens.ColorDrawerBorder);
            AddBrush(r, "Brush.DrawerScrim", ThemeTokens.ColorDrawerScrim);
            AddBrush(r, "Brush.TaskBackground", ThemeTokens.ColorTaskBackground);
            AddBrush(r, "Brush.TaskTrack", ThemeTokens.ColorTaskTrack);
            AddBrush(r, "Brush.ToastBackground", ThemeTokens.ColorToastBackground);
            AddBrush(r, "Brush.ToastBorder", ThemeTokens.ColorToastBorder);
            AddBrush(r, "Brush.DialogScrim", ThemeTokens.ColorDialogScrim);
            AddBrush(r, "Brush.NoteBackground", ThemeTokens.ColorNoteBackground);
            AddBrush(r, "Brush.NoteBorder", ThemeTokens.ColorNoteBorder);
            AddBrush(r, "Brush.NoteText", ThemeTokens.ColorNoteText);
            AddBrush(r, "Brush.NoteWarnBackground", ThemeTokens.ColorNoteWarnBackground);
            AddBrush(r, "Brush.NoteWarnBorder", ThemeTokens.ColorNoteWarnBorder);
            AddBrush(r, "Brush.NoteWarnText", ThemeTokens.ColorNoteWarnText);
            AddBrush(r, "Brush.NoteWarnIcon", ThemeTokens.ColorNoteWarnIcon);
            AddBrush(r, "Brush.SwitchTrack", ThemeTokens.ColorSwitchTrack);
            AddBrush(r, "Brush.SwitchTrackChecked", ThemeTokens.ColorSwitchTrackChecked);
            AddBrush(r, "Brush.SwitchBorderChecked", ThemeTokens.ColorSwitchBorderChecked);
            AddBrush(r, "Brush.SwitchThumb", ThemeTokens.ColorSwitchThumb);
            AddBrush(r, "Brush.SwitchThumbChecked", ThemeTokens.ColorSwitchThumbChecked);
            AddBrush(r, "Brush.SegActive", ThemeTokens.ColorSegActive);
            AddBrush(r, "Brush.SegActiveText", ThemeTokens.ColorSegActiveText);
            AddBrush(r, "Brush.SliderThumb", ThemeTokens.ColorSliderThumb);
            AddBrush(r, "Brush.SliderTrack", ThemeTokens.ColorSliderTrack);
            AddBrush(r, "Brush.SliderFill", ThemeTokens.ColorSliderFill);
            r["TextControlBorderBrushFocused"] = new SolidColorBrush(Colors.Transparent);
            r["TextControlBorderBrushPointerOver"] = new SolidColorBrush(Colors.Transparent);
            r["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
            r["TextControlBackgroundFocused"] = new SolidColorBrush(Colors.Transparent);
            r["SliderTrackFill"] = new SolidColorBrush(Colors.Transparent);
            r["SliderTrackFillPointerOver"] = new SolidColorBrush(Colors.Transparent);
            r["SliderTrackValueFill"] = new SolidColorBrush(Colors.Transparent);
            r["SliderTrackValueFillPointerOver"] = new SolidColorBrush(Colors.Transparent);
            AddBrush(r, "ComboBoxDropDownBackground", ThemeTokens.ColorDialog);
            AddBrush(r, "ComboBoxDropDownBorderBrush", ThemeTokens.ColorLineStrong);
            AddBrush(r, "ComboBoxItemBackground", ThemeTokens.ColorTransparent);
            AddBrush(r, "ComboBoxItemBackgroundPointerOver", ThemeTokens.ColorMenuItemHover);
            AddBrush(r, "ComboBoxItemBackgroundSelected", ThemeTokens.ColorDlLoaderActive);
            AddBrush(r, "ComboBoxItemBackgroundSelectedPointerOver", ThemeTokens.ColorDlLoaderActive);
            AddBrush(r, "ComboBoxItemForeground", ThemeTokens.ColorTextSecondary);
            AddBrush(r, "ComboBoxItemForegroundPointerOver", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "ComboBoxItemForegroundSelected", ThemeTokens.ColorTextPrimary);
            AddBrush(r, "Brush.RangeValue", ThemeTokens.ColorRangeValue);
            AddBrush(r, "Brush.SaveIdleDot", ThemeTokens.ColorSaveIdleDot);
            AddBrush(r, "Brush.SaveDone", ThemeTokens.ColorSaveDone);
            AddBrush(r, "Brush.SaveDoneDot", ThemeTokens.ColorSaveDoneDot);
            AddBrush(r, "Brush.LineSoft", ThemeTokens.ColorSurface);

            AddBrush(r, "Brush.BrandGlow", ThemeTokens.ColorBrandGlow);
            AddBrush(r, "Brush.VersionBadgeText", ThemeTokens.ColorVersionBadgeText);
            AddBrush(r, "Brush.VersionBadgeBackground", ThemeTokens.ColorVersionBadgeBackground);
            AddBrush(r, "Brush.TabPillBorder", ThemeTokens.ColorTabPillBorder);
            AddBrush(r, "Brush.SearchBackground", ThemeTokens.ColorSearchBackground);
            AddBrush(r, "Brush.KeyboardBackground", ThemeTokens.ColorKeyboardBackground);
            AddBrush(r, "Brush.DangerHover", ThemeTokens.ColorDangerHover);
            AddBrush(r, "Brush.PrimaryBorder", ThemeTokens.ColorPrimaryBorder);
            AddBrush(r, "Brush.PrimaryPressedText", ThemeTokens.ColorPrimaryPressedText);
            AddBrush(r, "Brush.VersionBox", ThemeTokens.ColorVersionBox);
            AddBrush(r, "Brush.VersionRowHover", ThemeTokens.ColorVersionRowHover);
            AddBrush(r, "Brush.VersionRowActiveBorder", ThemeTokens.ColorVersionRowActiveBorder);
            AddBrush(r, "Brush.VersionBadgeBorder", ThemeTokens.ColorVersionBadgeBorder);
            AddBrush(r, "Brush.VersionBadgeTextBright", ThemeTokens.ColorVersionBadgeTextBright);
            AddBrush(r, "Brush.AvatarBackground", ThemeTokens.ColorAvatarBackground);
            AddBrush(r, "Brush.AccountStatus", ThemeTokens.ColorAccountStatus);
            AddBrush(r, "Brush.NewsRuleStart", ThemeTokens.ColorNewsRuleStart);
            AddBrush(r, "Brush.NewsRuleMiddle", ThemeTokens.ColorNewsRuleMiddle);
            AddBrush(r, "Brush.NewsRuleEnd", ThemeTokens.ColorNewsRuleEnd);
            AddBrush(r, "Brush.NewsHeroStart", ThemeTokens.ColorNewsHeroStart);
            AddBrush(r, "Brush.NewsHeroMiddle", ThemeTokens.ColorNewsHeroMiddle);
            AddBrush(r, "Brush.NewsHeroEnd", ThemeTokens.ColorNewsHeroEnd);
            AddBrush(r, "Brush.NewsShadeMiddle", ThemeTokens.ColorNewsShadeMiddle);
            AddBrush(r, "Brush.NewsShadeEnd", ThemeTokens.ColorNewsShadeEnd);
            AddBrush(r, "Brush.NewsDescription", ThemeTokens.ColorNewsDescription);
            AddBrush(r, "Brush.NewsButton", ThemeTokens.ColorNewsButton);
            AddBrush(r, "Brush.NewsButtonBorder", ThemeTokens.ColorNewsButtonBorder);
            AddBrush(r, "Brush.RoomPickHover", ThemeTokens.ColorRoomPickHover);
            AddBrush(r, "Brush.RoomState", ThemeTokens.ColorRoomState);
            AddBrush(r, "Brush.RoomText", ThemeTokens.ColorRoomText);
            AddBrush(r, "Brush.ConnectionLog", ThemeTokens.ColorConnectionLog);
            AddBrush(r, "Brush.NetworkBar", ThemeTokens.ColorNetworkBar);
            AddBrush(r, "Brush.NetworkTabText", ThemeTokens.ColorNetworkTabText);
            AddBrush(r, "Brush.PlaceholderBorder", ThemeTokens.ColorPlaceholderBorder);
            AddBrush(r, "Brush.PlaceholderText", ThemeTokens.ColorPlaceholderText);
            AddBrush(r, "Brush.PlaceholderTag", ThemeTokens.ColorPlaceholderTag);
            AddBrush(r, "Brush.LogBackground", ThemeTokens.ColorLogBackground);

            AddGradient(r, "Brush.AccentButton", ThemeTokens.ColorAccentHover, ThemeTokens.ColorAccent, ThemeTokens.ColorAccentPressed, 0.52, 0, 0, 1, 0);
            AddGradient(r, "Brush.TabPill", ThemeTokens.ColorTabPillStart, ThemeTokens.ColorTabPillStart, ThemeTokens.ColorTabPillEnd, 0.5, 0, 0, 1, 0);
            AddGradient(r, "Brush.NewsSky", ThemeTokens.ColorNewsSkyStart, ThemeTokens.ColorNewsSkyStart, ThemeTokens.ColorNewsSkyEnd, 0.5, 0, 0, 1, 0);
            AddGradient(r, "Brush.Moon", ThemeTokens.ColorMoonGradientStart, ThemeTokens.ColorMoonGradientMiddle, ThemeTokens.ColorMoonGradientEnd, 0.55, 0.1667, 0.0833, 0.8333, 0.9167);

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

            r["CornerRadius.Card"] = new CornerRadius(ThemeTokens.CornerRadiusCard);
            r["CornerRadius.Nested"] = new CornerRadius(ThemeTokens.CornerRadiusNested);
            r["CornerRadius.Control"] = new CornerRadius(ThemeTokens.CornerRadiusControl);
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
            r["CornerRadius.Modal"] = new CornerRadius(ThemeTokens.CornerRadiusModal);
            r["CornerRadius.Toast"] = new CornerRadius(ThemeTokens.CornerRadiusToast);
            r["CornerRadius.NetworkBar"] = new CornerRadius(ThemeTokens.CornerRadiusNetworkBar);
            r["CornerRadius.NetworkTab"] = new CornerRadius(ThemeTokens.CornerRadiusNetworkTab);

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
            AddDesignResources(r);
            AddMultiplayerResources(r);
            IconResources.Add(r);
            return r;
        }

        private static void AddMultiplayerResources(IResourceDictionary r)
        {
            AddBrush(r, "Brush.MpTitle", ThemeTokens.ColorMpTitle);
            AddBrush(r, "Brush.MpCard", ThemeTokens.ColorMpCardBackground);
            AddBrush(r, "Brush.MpCardBorder", ThemeTokens.ColorMpCardBorder);
            AddBrush(r, "Brush.MpCardHeadTitle", ThemeTokens.ColorMpCardHeadTitle);
            AddLinear(r, "Brush.MpCoreCard", ThemeTokens.ColorMpCoreCardTop, ThemeTokens.ColorMpCoreCardBottom, 0, 0, 0, 1);
            AddBrush(r, "Brush.MpCoreSkinSolid", ThemeTokens.ColorMpCoreSkinSolid);
            AddLinear45(r, "Brush.MpCoreSkin", ThemeTokens.ColorMpCoreSkinStart, ThemeTokens.ColorMpCoreSkinEnd, 160);
            AddBrush(r, "Brush.MpCoreName", ThemeTokens.ColorMpCoreName);
            AddLinear45(r, "Brush.MpAvatar", ThemeTokens.ColorMpAvatarStart, ThemeTokens.ColorMpAvatarEnd, 160);
            AddBrush(r, "Brush.MpPresenceOnline", ThemeTokens.ColorMpPresenceOnline);
            AddBrush(r, "Brush.MpPresenceIdle", ThemeTokens.ColorMpPresenceIdle);
            AddBrush(r, "Brush.MpOfflineName", ThemeTokens.ColorMpOfflineName);
            AddBrush(r, "Brush.MpFriendSub", ThemeTokens.ColorMpFriendSub);
            AddBrush(r, "Brush.MpNote", ThemeTokens.ColorMpNote);
            AddBrush(r, "Brush.MpPickerBackground", ThemeTokens.ColorMpPickerBackground);
            AddBrush(r, "Brush.MpPickerHover", ThemeTokens.ColorMpPickerHover);
            AddBrush(r, "Brush.MpPickerHoverBorder", ThemeTokens.ColorMpPickerHoverBorder);
            AddBrush(r, "Brush.MpPickerCaption", ThemeTokens.ColorMpPickerCaption);
            AddBrush(r, "Brush.MpSecondaryBackground", ThemeTokens.ColorMpSecondaryBackground);
            AddBrush(r, "Brush.MpSecondaryHover", ThemeTokens.ColorMpSecondaryHover);
            AddBrush(r, "Brush.MpSecondaryBorderHover", ThemeTokens.ColorMpSecondaryBorderHover);
            AddBrush(r, "Brush.MpJoinInputBackground", ThemeTokens.ColorMpJoinInputBackground);
            AddBrush(r, "Brush.MpJoinInputHover", ThemeTokens.ColorMpJoinInputHover);
            AddBrush(r, "Brush.MpJoinInputFocus", ThemeTokens.ColorMpJoinInputFocus);
            AddBrush(r, "Brush.MpJoinInputFocusBorder", ThemeTokens.ColorMpJoinInputFocusBorder);
            AddBrush(r, "Brush.MpFieldPlaceholder", ThemeTokens.ColorMpFieldPlaceholder);
            AddBrush(r, "Brush.MpLogBackground", ThemeTokens.ColorMpLogBackground);
            AddBrush(r, "Brush.MpLogBorder", ThemeTokens.ColorMpLogBorder);
            AddBrush(r, "Brush.MpLogText", ThemeTokens.ColorMpLogText);
            AddBrush(r, "Brush.MpLogMuted", ThemeTokens.ColorMpLogMuted);
            AddBrush(r, "Brush.MpLogButtonActiveBackground", ThemeTokens.ColorMpLogButtonActiveBackground);
            AddBrush(r, "Brush.MpLogButtonActiveBorder", ThemeTokens.ColorMpLogButtonActiveBorder);
            AddBrush(r, "Brush.MpLogButtonActiveText", ThemeTokens.ColorMpLogButtonActiveText);
            AddBrush(r, "Brush.MpNetBarHoverBackground", ThemeTokens.ColorMpNetBarHoverBackground);
            AddBrush(r, "Brush.MpNetBarBorder", ThemeTokens.ColorMpNetBarBorder);
            AddBrush(r, "Brush.MpNetBarHoverBorder", ThemeTokens.ColorMpNetBarHoverBorder);
            AddBrush(r, "Brush.MpNetBarLabel", ThemeTokens.ColorMpNetBarLabel);
            AddBrush(r, "Brush.MpNetBarHoverRow", ThemeTokens.ColorMpNetBarHoverRow);
            AddLinear(r, "Brush.MpEmptyCard", ThemeTokens.ColorMpEmptyCardTop, ThemeTokens.ColorMpEmptyCardBottom, 0, 0, 0, 1);
            AddLinear(r, "Brush.MpEmptyIcon", ThemeTokens.ColorMpEmptyIconStart, ThemeTokens.ColorMpEmptyIconEnd, 0, 0, 0, 1);
            AddBrush(r, "Brush.MpEmptyTagBackground", ThemeTokens.ColorMpEmptyTagBackground);
            AddLinear45(r, "Brush.MpPickerIcon", ThemeTokens.ColorMpPickerIconStart, ThemeTokens.ColorMpPickerIconEnd, 160);
            AddStops(r, "Brush.MpCardRule", true,
                new GradientStop(Color.Parse(ThemeTokens.ColorMpRuleStart), 0),
                new GradientStop(Color.Parse(ThemeTokens.ColorMpRuleMiddle), 0.62),
                new GradientStop(Color.Parse(ThemeTokens.ColorMpRuleEnd), 1));

            r["Shadow.MpCard"] = Shadows(Child(0, 1, 0, 0, ThemeTokens.ColorMpCardInset, true));
            r["Shadow.MpCoreSkin"] = Shadows(
                Child(0, 0, 0, 1, ThemeTokens.ColorMpCoreSkinRing, false),
                Child(0, 1, 0, 0, ThemeTokens.ColorMpCoreSkinInset, true),
                Child(0, 2, 8, 0, ThemeTokens.ColorMpCoreSkinShadow, false));
            r["Shadow.MpAvatar"] = Shadows(
                Child(0, 1, 0, 0, ThemeTokens.ColorMpAvatarInsetTop, true),
                Child(0, -1, 0, 0, ThemeTokens.ColorMpAvatarInsetBottom, true),
                Child(0, 2, 7, 0, ThemeTokens.ColorMpAvatarShadow, false));
            r["Shadow.MpPresence"] = Shadows(Child(0, 0, 0, 2, ThemeTokens.ColorMpPresenceRing, false));
            r["Shadow.MpRoomDot"] = Shadows(Child(0, 0, 0, 3, ThemeTokens.ColorMpRoomDotHalo, false));
            r["Shadow.MpPickerInset"] = Shadows(Child(0, 1, 0, 0, ThemeTokens.ColorMpPickerInset, true));
            r["Shadow.MpPrimary"] = Shadows(
                Child(0, 1, 0, 0, ThemeTokens.ColorMpPrimaryInsetTop, true),
                Child(0, -1, 0, 0, ThemeTokens.ColorMpPrimaryInsetBottom, true),
                Child(0, 4, 16, 0, ThemeTokens.ColorMpPrimaryShadow, false));
            r["Shadow.MpPrimaryHover"] = Shadows(
                Child(0, 1, 0, 0, ThemeTokens.ColorMpPrimaryHoverInsetTop, true),
                Child(0, -1, 0, 0, ThemeTokens.ColorMpPrimaryInsetBottom, true),
                Child(0, 6, 22, 0, ThemeTokens.ColorMpPrimaryShadowHover, false));
            r["Shadow.MpPrimaryFocus"] = Shadows(Child(0, 0, 0, 2, ThemeTokens.ColorMpPrimaryFocusRing, false));
            r["Shadow.MpFieldFocus"] = Shadows(Child(0, 0, 0, 3, ThemeTokens.ColorFocusHalo, false));
            r["Shadow.MpLog"] = Shadows(Child(0, 1, 0, 0, ThemeTokens.ColorMpLogInset, true));
            r["Shadow.MpNetBar"] = Shadows(
                Child(0, 12, 34, 0, ThemeTokens.ColorMpNetBarShadowDeep, false),
                Child(0, 2, 8, 0, ThemeTokens.ColorMpNetBarShadowSoft, false),
                Child(0, 1, 0, 0, ThemeTokens.ColorMpNetBarInset, true));
            r["Shadow.MpNetBarHover"] = Shadows(
                Child(0, 14, 38, 0, ThemeTokens.ColorMpNetBarShadowDeepHover, false),
                Child(0, 2, 8, 0, ThemeTokens.ColorMpNetBarShadowSoftHover, false),
                Child(0, 1, 0, 0, ThemeTokens.ColorMpNetBarInsetHover, true));
            r["Shadow.MpNetPill"] = Shadows(
                Child(0, 2, 10, 0, ThemeTokens.ColorMpNetPillShadow, false),
                Child(0, 1, 0, 0, ThemeTokens.ColorMpNetPillInset, true));
            r["Shadow.MpEmptyCard"] = Shadows(
                Child(0, 1, 0, 0, ThemeTokens.ColorMpEmptyCardInset, true),
                Child(0, 18, 48, 0, ThemeTokens.ColorMpEmptyCardShadow, false));
            r["Shadow.MpEmptyIcon"] = Shadows(
                Child(0, 1, 0, 0, ThemeTokens.ColorMpEmptyIconInset, true),
                Child(0, 5, 18, 0, ThemeTokens.ColorMpEmptyIconShadow, false));
            r["Shadow.MpNetFocus"] = Shadows(Child(0, 0, 0, 2, ThemeTokens.ColorMpNetBarFocusRing, true));
            r["Shadow.None"] = Shadows(Child(0, 0, 0, 0, ThemeTokens.ColorTransparent, false));
        }

        private static void AddDesignResources(IResourceDictionary r)
        {
            AddBrush(r, "Brush.TextDim", ThemeTokens.ColorTextDim);
            AddBrush(r, "Brush.TextFaint", ThemeTokens.ColorTextFaint);
            AddBrush(r, "Brush.TabTextActive", ThemeTokens.ColorTabTextActive);
            AddBrush(r, "Brush.BrandName", ThemeTokens.ColorBrandName);
            AddBrush(r, "Brush.TabBarBorder", ThemeTokens.ColorTabBarBorder);
            AddBrush(r, "Brush.SearchHover", ThemeTokens.ColorSearchHover);
            AddBrush(r, "Brush.SearchFocus", ThemeTokens.ColorSearchFocus);
            AddBrush(r, "Brush.SearchFocusBorder", ThemeTokens.ColorSearchFocusBorder);
            AddBrush(r, "Brush.SearchPlaceholder", ThemeTokens.ColorSearchPlaceholder);
            AddBrush(r, "Brush.SearchKbdBackground", ThemeTokens.ColorSearchKbdBackground);
            AddBrush(r, "Brush.PlayShadow", ThemeTokens.ColorPlayShadow);
            AddBrush(r, "Brush.AccountMenuBorder", ThemeTokens.ColorAccountMenuBorder);
            AddBrush(r, "Brush.AccountMenuHover", ThemeTokens.ColorAccountMenuHover);
            AddBrush(r, "Brush.VersionIconTextShadow", ThemeTokens.ColorVersionIconTextShadow);
            AddBrush(r, "Brush.VerName", ThemeTokens.ColorVerName);
            AddBrush(r, "Brush.VerNameActive", ThemeTokens.ColorVerNameActive);
            AddBrush(r, "Brush.VerSub", ThemeTokens.ColorVerSub);
            AddBrush(r, "Brush.VerSubActive", ThemeTokens.ColorVerSubActive);
            AddBrush(r, "Brush.VersionCardBackground", ThemeTokens.ColorVersionCardBackground);
            AddBrush(r, "Brush.VersionCardBorder", ThemeTokens.ColorVersionCardBorder);
            AddBrush(r, "Brush.GhostBackground", ThemeTokens.ColorGhostBackground);
            AddBrush(r, "Brush.GhostBackgroundHover", ThemeTokens.ColorGhostBackgroundHover);
            AddBrush(r, "Brush.GhostBorderHover", ThemeTokens.ColorGhostBorderHover);
            AddBrush(r, "Brush.NewsCardBackground", ThemeTokens.ColorNewsCardBackground);
            AddBrush(r, "Brush.NewsTitleText", ThemeTokens.ColorNewsTitleText);
            AddBrush(r, "Brush.NewsHeadline", ThemeTokens.ColorNewsHeadline);
            AddBrush(r, "Brush.NewsGridLine", ThemeTokens.ColorNewsGridLine);
            AddBrush(r, "Brush.NewsButtonHover", ThemeTokens.ColorNewsButtonHover);
            AddBrush(r, "Brush.NewsButtonBorderHover", ThemeTokens.ColorNewsButtonBorderHover);
            AddBrush(r, "Brush.DockBackground", ThemeTokens.ColorDockBackground);
            AddBrush(r, "Brush.DockBackgroundHover", ThemeTokens.ColorDockBackgroundHover);
            AddBrush(r, "Brush.DockBorderHover", ThemeTokens.ColorDockBorderHover);
            AddBrush(r, "Brush.ListHeadBackground", ThemeTokens.ColorListHeadBackground);
            AddBrush(r, "Brush.ListHeadHover", ThemeTokens.ColorListHeadHover);
            AddBrush(r, "Brush.ListHeadFocus", ThemeTokens.ColorListHeadFocus);
            AddBrush(r, "Brush.ListHeadFocusBorder", ThemeTokens.ColorListHeadFocusBorder);
            AddBrush(r, "Brush.ListHeadPlaceholder", ThemeTokens.ColorListHeadPlaceholder);
            AddBrush(r, "Brush.WindowControlHover", ThemeTokens.ColorWindowControlHover);
            AddBrush(r, "Brush.WindowControlActive", ThemeTokens.ColorWindowControlActive);
            AddBrush(r, "Brush.DockIconHover", ThemeTokens.ColorDockIconHover);
            AddBrush(r, "Brush.CardSurface", ThemeTokens.ColorCardSurface);
            AddBrush(r, "Brush.CardSurfaceHover", ThemeTokens.ColorCardSurfaceHover);
            AddBrush(r, "Brush.CardBorder", ThemeTokens.ColorCardBorder);
            AddBrush(r, "Brush.CardBorderStrong", ThemeTokens.ColorCardBorderStrong);
            AddBrush(r, "Brush.FieldBackground", ThemeTokens.ColorFieldBackground);
            AddBrush(r, "Brush.FieldBackgroundHover", ThemeTokens.ColorFieldBackgroundHover);
            AddBrush(r, "Brush.FieldBorder", ThemeTokens.ColorFieldBorder);
            AddBrush(r, "Brush.FieldBorderFocus", ThemeTokens.ColorFieldBorderFocus);
            AddBrush(r, "Brush.FieldPlaceholder", ThemeTokens.ColorFieldPlaceholder);
            AddBrush(r, "Brush.ScrimStrong", ThemeTokens.ColorScrimStrong);
            AddBrush(r, "Brush.AccentLineStrong", ThemeTokens.ColorAccentLineStrong);
            AddBrush(r, "Brush.AccentLineSoft", ThemeTokens.ColorAccentLineSoft);

            AddLinear(r, "Brush.TabBar", ThemeTokens.ColorTabBarStart, ThemeTokens.ColorTabBarEnd, 0, 0, 0, 1);
            AddLinear(r, "Brush.PlayButton", ThemeTokens.ColorPlayStart, ThemeTokens.ColorPlayMiddle, ThemeTokens.ColorPlayEnd, 0.52);
            AddLinear(r, "Brush.AccountCard", ThemeTokens.ColorAccountCardTop, ThemeTokens.ColorAccountCardBottom, 0, 0, 0, 1);
            AddLinear(r, "Brush.VersionActiveRow", ThemeTokens.ColorVersionActiveTop, ThemeTokens.ColorVersionActiveBottom, 0, 0, 0, 1);
            AddLinear(r, "Brush.NewsHeroBackground", ThemeTokens.ColorNewsHeroStart, ThemeTokens.ColorNewsHeroMiddle, ThemeTokens.ColorNewsHeroEnd, 0.46);
            AddLinear45(r, "Brush.VersionIconFabric", ThemeTokens.ColorVersionIconFabricStart, ThemeTokens.ColorVersionIconFabricEnd, 160);
            AddLinear45(r, "Brush.VersionIconForge", ThemeTokens.ColorVersionIconForgeStart, ThemeTokens.ColorVersionIconForgeEnd, 160);
            AddLinear45(r, "Brush.VersionIconNeoForge", ThemeTokens.ColorVersionIconNeoForgeStart, ThemeTokens.ColorVersionIconNeoForgeEnd, 160);
            AddLinear45(r, "Brush.VersionIconVanilla", ThemeTokens.ColorVersionIconVanillaStart, ThemeTokens.ColorVersionIconVanillaEnd, 160);
            AddLinear45(r, "Brush.VersionIconOptiFine", ThemeTokens.ColorVersionIconOptiFineStart, ThemeTokens.ColorVersionIconOptiFineEnd, 160);
            AddLinear(r, "Brush.NewsButton", ThemeTokens.ColorNewsButton, ThemeTokens.ColorNewsButton, 0, 0, 0, 1);
            AddLinear(r, "Brush.PlayButtonHover", ThemeTokens.ColorPlayStartHover, ThemeTokens.ColorPlayMiddleHover,
                ThemeTokens.ColorPlayEndHover, 0.52);
            AddStops(r, "Brush.NewsHeroTopShade", false,
                new GradientStop(Color.Parse(ThemeTokens.ColorNewsTopShade), 0),
                new GradientStop(Color.Parse("#00090B12"), 0.13));
            AddStops(r, "Brush.NewsHeroBottomShade", false,
                new GradientStop(Color.Parse("#0008090D"), 0.4),
                new GradientStop(Color.Parse(ThemeTokens.ColorNewsBottomShadeMiddle), 0.76),
                new GradientStop(Color.Parse(ThemeTokens.ColorNewsBottomShadeEnd), 1));
            r["Brush.NewsGrid"] = CreateGridBrush(64, ThemeTokens.ColorNewsGridLine);
            r["Brush.NewsGridFade"] = CreateRadialFade(ThemeTokens.ColorNewsGridFade);
            r["Brush.TaskProgress"] = CreateHorizontalGradient(ThemeTokens.ColorTaskProgressStart, ThemeTokens.ColorTaskProgressEnd);
            r["Brush.DlRail"] = CreateVerticalGradient(ThemeTokens.ColorDlRailTop, ThemeTokens.ColorDlRailBottom);
            r["Brush.DlListbox"] = new SolidColorBrush(Color.Parse(ThemeTokens.ColorDlListbox));
            r["Brush.DlBadge"] = CreateDiagonalGradient(ThemeTokens.ColorDlBadgeTop, ThemeTokens.ColorDlBadgeBottom, 160);
            r["Brush.DlGet"] = new SolidColorBrush(Color.Parse(ThemeTokens.ColorDlGetBackground));
            r["Brush.DlPillActive"] = new SolidColorBrush(Color.Parse(ThemeTokens.ColorDlPillActive));
            r["Brush.DlFilterBackground"] = new SolidColorBrush(Color.Parse(ThemeTokens.ColorDlFilterBackground));
            r["Brush.DlResIcon"] = CreateDiagonalGradient(ThemeTokens.ColorDlResIconTop, ThemeTokens.ColorDlResIconBottom, 160);
            r["Brush.DlTasksActive"] = new SolidColorBrush(Color.Parse(ThemeTokens.ColorDlTasksActiveBackground));
            r["Brush.DlBadgePop"] = new SolidColorBrush(Color.Parse(ThemeTokens.ColorDlBadgePopBackground));
            r["Shadow.DlRail"] = Shadows(Child(0, 1, 0, 0, ThemeTokens.ColorDlRailInset, true));
            r["Shadow.DlBadge"] = Shadows(
                Child(0, 1, 0, 0, "#14FFFFFF", true),
                Child(0, 2, 7, 0, "#3D000000", false));
            r["Shadow.DlFilter"] = Shadows(Child(0, 1, 0, 0, "#09FFFFFF", true));
            r["Shadow.DlPillActive"] = Shadows(Child(0, 1, 0, 0, "#0DFFFFFF", true));
            r["Shadow.FocusInset"] = Shadows(Child(0, 0, 0, 2, "#8093A7FF", true));
            r["Shadow.FocusStrong"] = Shadows(Child(0, 0, 0, 2, "#E6A3B2FF", false));
            r["Shadow.BtnPrimary"] = Shadows(Child(0, 1, 0, 0, "#3DFFFFFF", true), Child(0, -1, 0, 0, "#29000000", true), Child(0, 5, 18, 0, "#386E87FF", false));
            r["Shadow.FocusOuter"] = Shadows(Child(0, 0, 0, 3, "#1F93A7FF", false));
            r["Shadow.Drawer"] = Shadows(Child(-24, 0, 60, 0, "#80000000", false));
            r["Shadow.Dialog"] = Shadows(
                Child(0, 24, 64, 0, "#9E000000", false),
                Child(0, 4, 14, 0, "#66000000", false),
                Child(0, 1, 0, 0, "#17FFFFFF", true));

            AddStops(r, "Brush.TopBarLine", false,
                new GradientStop(Color.Parse("#0093A7FF"), 0),
                new GradientStop(Color.Parse(ThemeTokens.ColorAccentLineSoft), 0.22),
                new GradientStop(Color.Parse(ThemeTokens.ColorAccentLineStrong), 0.5),
                new GradientStop(Color.Parse(ThemeTokens.ColorAccentLineSoft), 0.78),
                new GradientStop(Color.Parse("#0093A7FF"), 1));
            AddStops(r, "Brush.NewsRule", true,
                new GradientStop(Color.Parse(ThemeTokens.ColorNewsRuleStart), 0),
                new GradientStop(Color.Parse(ThemeTokens.ColorNewsRuleMiddle), 0.62),
                new GradientStop(Color.Parse(ThemeTokens.ColorNewsRuleEnd), 1));

            r["Ease.Out"] = new SplineEasing(ThemeTokens.EaseControlX1, ThemeTokens.EaseControlY1,
                ThemeTokens.EaseControlX2, ThemeTokens.EaseControlY2);
            r["Ease.Spring"] = new SplineEasing(ThemeTokens.EaseSpringX1, ThemeTokens.EaseSpringY1,
                ThemeTokens.EaseSpringX2, ThemeTokens.EaseSpringY2);

            AddRadial(r, "Brush.BackgroundGlowTop", ThemeTokens.ColorBackgroundGlowPrimary, 0.5, -0.14, 1100, 460, 0.7);
            AddRadial(r, "Brush.BackgroundGlowLeft", ThemeTokens.ColorBackgroundGlowLeft, 0.06, -0.06, 680, 340, 0.62);
            AddRadial(r, "Brush.BackgroundGlowRight", ThemeTokens.ColorBackgroundGlowRight, 0.96, 0.02, 620, 320, 0.6);
            AddRadial(r, "Brush.NewsGlowPrimary", ThemeTokens.ColorNewsGlowPrimary, 0.78, 0.04, 1.2, 0.92, 0.58);
            AddRadial(r, "Brush.NewsGlowSecondary", ThemeTokens.ColorNewsGlowSecondary, 0.1, 1, 0.88, 0.7, 0.64);

            r["Shadow.TopBar"] = Shadows(Child(0, 1, 0, 0, ThemeTokens.ColorTopBarHighlight, true));
            r["Shadow.Tabs"] = Shadows(
                Child(0, 1, 0, 0, ThemeTokens.ColorTabBarInsetTop, true),
                Child(0, -1, 0, 0, ThemeTokens.ColorTabBarInsetBottom, true));
            r["Shadow.TabPill"] = Shadows(
                Child(0, 2, 10, 0, "#61000000", false),
                Child(0, 1, 0, 0, "#17FFFFFF", true));
            r["Shadow.Search"] = Shadows(Child(0, 1, 0, 0, "#08FFFFFF", true));
            r["Shadow.SearchFocus"] = Shadows(
                Child(0, 0, 0, 3, ThemeTokens.ColorFocusHalo, false),
                Child(0, 1, 0, 0, "#0DFFFFFF", true));
            r["Shadow.Play"] = Shadows(
                Child(0, 1, 0, 0, "#3DFFFFFF", true),
                Child(0, -1, 0, 0, "#29000000", true),
                Child(0, 6, 20, 0, ThemeTokens.ColorPlayShadow, false));
            r["Shadow.PlayHover"] = Shadows(
                Child(0, 1, 0, 0, "#47FFFFFF", true),
                Child(0, -1, 0, 0, "#29000000", true),
                Child(0, 8, 26, 0, ThemeTokens.ColorPlayShadowHover, false));
            r["Shadow.AccountCard"] = Shadows(Child(0, 1, 0, 0, "#0CFFFFFF", true));
            r["Shadow.AccountSkin"] = Shadows(Child(0, 2, 8, 0, ThemeTokens.ColorAccountSkinShadow, false));
            r["Shadow.AccountMenu"] = Shadows(
                Child(0, 14, 34, 0, ThemeTokens.ColorAccountMenuShadowDeep, false),
                Child(0, 2, 6, 0, ThemeTokens.ColorAccountMenuShadowSoft, false),
                Child(0, 1, 0, 0, ThemeTokens.ColorAccountMenuInset, true));
            r["Shadow.VersionIcon"] = Shadows(
                Child(0, 1, 0, 0, ThemeTokens.ColorVersionIconInsetTop, true),
                Child(0, -1, 0, 0, ThemeTokens.ColorVersionIconInsetBottom, true),
                Child(0, 2, 7, 0, "#57000000", false));
            r["Shadow.VersionActive"] = Shadows(Child(0, 1, 0, 0, "#0EFFFFFF", true));
            r["Shadow.VersionFocus"] = Shadows(Child(0, 0, 0, 3, "#1F93A7FF", false));
            r["Shadow.Dock"] = Shadows(
                Child(0, 4, 14, 0, ThemeTokens.ColorDockShadow, false),
                Child(0, 1, 0, 0, ThemeTokens.ColorDockInset, true));
            r["Shadow.DockFocus"] = Shadows(
                Child(0, 0, 0, 2, "#8C93A7FF", false),
                Child(0, 4, 14, 0, ThemeTokens.ColorDockShadow, false));
            r["Shadow.NewsCard"] = Shadows(Child(0, 1, 0, 0, ThemeTokens.ColorNewsCardInset, true));
            r["Shadow.FieldFocus"] = Shadows(Child(0, 0, 0, 3, ThemeTokens.ColorInputFocusHalo, false));
            r["Shadow.SecondaryHover"] = Shadows(Child(0, 1, 0, 0, "#0CFFFFFF", true));
            r["Shadow.CardHover"] = Shadows(Child(0, 8, 24, 0, "#4D000000", false));

            r["CornerRadius.Account"] = new CornerRadius(ThemeTokens.CornerRadiusAccount);
            r["CornerRadius.VersionBox"] = new CornerRadius(ThemeTokens.CornerRadiusVersionBox);
            r["CornerRadius.Play"] = new CornerRadius(ThemeTokens.CornerRadiusPlay);
            r["CornerRadius.GhostButton"] = new CornerRadius(ThemeTokens.CornerRadiusGhostButton);
            r["CornerRadius.NewsCard"] = new CornerRadius(ThemeTokens.CornerRadiusNewsCard);
            r["CornerRadius.AccountSkin"] = new CornerRadius(ThemeTokens.CornerRadiusAccountSkin);
            r["CornerRadius.VersionIcon"] = new CornerRadius(ThemeTokens.CornerRadiusVersionIcon);
            r["CornerRadius.Menu"] = new CornerRadius(ThemeTokens.CornerRadiusMenu);
            r["CornerRadius.FullPill"] = new CornerRadius(ThemeTokens.CornerRadiusFullPill);
            r["CornerRadius.NewsButton"] = new CornerRadius(ThemeTokens.CornerRadiusNewsButton);

            r["Size.TabPadding"] = ThemeTokens.SizeTabPadding;
            r["Size.AccountMore"] = ThemeTokens.SizeAccountMore;
            r["Size.VersionIcon"] = ThemeTokens.SizeVersionIcon;
            r["Size.VersionGear"] = ThemeTokens.SizeVersionGear;
            r["Size.ListHeadSearch"] = ThemeTokens.SizeListHeadSearch;
            r["Size.NewsButton"] = ThemeTokens.SizeNewsButton;
            r["Size.AccountSkin"] = ThemeTokens.SizeAccountSkin;
            r["Size.DockButton"] = ThemeTokens.SizeDockButton;
            r["Size.WindowControl"] = ThemeTokens.SizeWindowControl;
            r["FontSize.Brand"] = ThemeTokens.FontSizeBrand;
            r["FontSize.Tab"] = 13.0;
            r["FontSize.Search"] = 12.5;
            r["FontSize.AccountName"] = ThemeTokens.FontSizeAccountName;
            r["FontSize.AccountType"] = 11.0;
            r["FontSize.ListHeadTitle"] = 12.0;
            r["FontSize.VerName"] = 12.5;
            r["FontSize.VerSub"] = 10.5;
            r["FontSize.NewsHeadline"] = ThemeTokens.FontSizeNewsTitle;
            r["FontSize.NewsDesc"] = 11.5;
        }

        private static void AddLinear(IResourceDictionary r, string key, string start, string end,
            double sx, double sy, double ex, double ey)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(sx, sy, RelativeUnit.Relative),
                EndPoint = new RelativePoint(ex, ey, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(Color.Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(end), 1));
            r[key] = brush;
        }

        private static void AddLinear(IResourceDictionary r, string key, string start, string middle, string end, double middleOffset)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(Color.Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(middle), middleOffset));
            brush.GradientStops.Add(new GradientStop(Color.Parse(end), 1));
            r[key] = brush;
        }

        private static void AddLinear45(IResourceDictionary r, string key, string start, string end, double degrees)
        {
            double radians = degrees * Math.PI / 180.0;
            double dx = Math.Sin(radians);
            double dy = -Math.Cos(radians);
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5 - dx * 0.5, 0.5 - dy * 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5 + dx * 0.5, 0.5 + dy * 0.5, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(Color.Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(end), 1));
            r[key] = brush;
        }

        private static DrawingBrush CreateGridBrush(double size, string color)
        {
            var pen = new Pen(new SolidColorBrush(Color.Parse(color)), 1);
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing
            {
                Geometry = new LineGeometry(new Point(0.5, 0), new Point(0.5, size)),
                Pen = pen,
            });
            group.Children.Add(new GeometryDrawing
            {
                Geometry = new LineGeometry(new Point(0, 0.5), new Point(size, 0.5)),
                Pen = pen,
            });

            return new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                SourceRect = new RelativeRect(0, 0, 1, 1, RelativeUnit.Relative),
                DestinationRect = new RelativeRect(0, 0, size, size, RelativeUnit.Absolute),
                Stretch = Stretch.None,
            };
        }

        private static LinearGradientBrush CreateHorizontalGradient(string start, string end)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(Color.Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(end), 1));
            return brush;
        }

        private static LinearGradientBrush CreateVerticalGradient(string start, string end)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(Color.Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(end), 1));
            return brush;
        }

        private static LinearGradientBrush CreateDiagonalGradient(string start, string end, double degrees)
        {
            double radians = degrees * Math.PI / 180.0;
            double dx = Math.Sin(radians);
            double dy = -Math.Cos(radians);
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5 - dx * 0.5, 0.5 - dy * 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5 + dx * 0.5, 0.5 + dy * 0.5, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(Color.Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(end), 1));
            return brush;
        }

        private static RadialGradientBrush CreateRadialFade(string edgeColor)
        {
            var brush = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(1.1, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.88, RelativeUnit.Relative),
            };
            Color edge = Color.Parse(edgeColor);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, edge.R, edge.G, edge.B), 0.3));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(edge.A * 0.55), edge.R, edge.G, edge.B), 0.72));
            brush.GradientStops.Add(new GradientStop(edge, 1));
            return brush;
        }

        private static void AddStops(IResourceDictionary r, string key, bool horizontal, params GradientStop[] stops)
        {
            var brush = new LinearGradientBrush();
            if (horizontal)
            {
                brush.StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative);
                brush.EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative);
            }
            else
            {
                brush.StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative);
                brush.EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative);
            }

            for (int i = 0; i < stops.Length; i++)
            {
                brush.GradientStops.Add(stops[i]);
            }

            r[key] = brush;
        }

        private static void AddRadial(IResourceDictionary r, string key, string color,
            double centerX, double centerY, double radiusX, double radiusY, double fadeOffset)
        {
            var brush = new RadialGradientBrush
            {
                Center = new RelativePoint(centerX, centerY, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(centerX, centerY, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(radiusX, radiusX > 2 ? RelativeUnit.Absolute : RelativeUnit.Relative),
                RadiusY = new RelativeScalar(radiusY, radiusY > 2 ? RelativeUnit.Absolute : RelativeUnit.Relative),
            };
            Color solid = Color.Parse(color);
            brush.GradientStops.Add(new GradientStop(solid, 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, solid.R, solid.G, solid.B), fadeOffset));
            r[key] = brush;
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

        public static void ApplyAccent(IResourceDictionary r)
        {
            AddBrush(r, "Brush.Accent", ThemeTokens.ColorAccent);
            AddBrush(r, "Brush.AccentHover", ThemeTokens.ColorAccentHover);
            AddBrush(r, "Brush.AccentPressed", ThemeTokens.ColorAccentPressed);
            AddBrush(r, "Brush.AccentSoft", ThemeTokens.ColorAccentSoft);
            AddBrush(r, "Brush.AccentSoft2", ThemeTokens.ColorAccentSoft2);
            AddBrush(r, "Brush.AccentForeground", ThemeTokens.ColorAccentForeground);
            AddGradient(r, "Brush.AccentButton", ThemeTokens.ColorAccentHover, ThemeTokens.ColorAccent, ThemeTokens.ColorAccentPressed, 0.52, 0, 0, 1, 0);
        }

        private static void AddBrush(IResourceDictionary r, string key, string token)
        {
            r[key] = new SolidColorBrush(Color.Parse(token));
        }

        private static void AddGradient(IResourceDictionary r, string key, string start, string middle, string end,
            double middleOffset, double sx, double sy, double ex, double ey)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(sx, sy, RelativeUnit.Relative),
                EndPoint = new RelativePoint(ex, ey, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(Color.Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(middle), middleOffset));
            brush.GradientStops.Add(new GradientStop(Color.Parse(end), 1));
            r[key] = brush;
        }

        private static void AddThickness(IResourceDictionary r, string key, double left, double top, double right, double bottom)
        {
            r[key] = new Thickness(left, top, right, bottom);
        }
    }
}
