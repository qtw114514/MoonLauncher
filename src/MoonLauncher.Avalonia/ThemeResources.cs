using System;
using Avalonia;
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
            IconResources.Add(r);
            return r;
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
