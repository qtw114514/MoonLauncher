using Avalonia;
using Avalonia.Media;
using Avalonia.Controls;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia
{
    internal static class ThemeResources
    {
        public static ResourceDictionary Create()
        {
            var resources = new ResourceDictionary();
            AddBrush(resources, "Brush.Background", ThemeTokens.ColorBackground);
            AddBrush(resources, "Brush.Surface", ThemeTokens.ColorSurface);
            AddBrush(resources, "Brush.Card", ThemeTokens.ColorCard);
            AddBrush(resources, "Brush.ControlHover", ThemeTokens.ColorControlHover);
            AddBrush(resources, "Brush.CardHover", ThemeTokens.ColorCardHover);
            AddBrush(resources, "Brush.Elevated", ThemeTokens.ColorElevated);
            AddBrush(resources, "Brush.Dialog", ThemeTokens.ColorDialog);
            AddBrush(resources, "Brush.Scrim", ThemeTokens.ColorScrim);
            AddBrush(resources, "Brush.Border", ThemeTokens.ColorBorder);
            AddBrush(resources, "Brush.ControlBorder", ThemeTokens.ColorControlBorder);
            AddBrush(resources, "Brush.Line", ThemeTokens.ColorLine);
            AddBrush(resources, "Brush.LineStrong", ThemeTokens.ColorLineStrong);
            AddBrush(resources, "Brush.TextPrimary", ThemeTokens.ColorTextPrimary);
            AddBrush(resources, "Brush.TextSecondary", ThemeTokens.ColorTextSecondary);
            AddBrush(resources, "Brush.TextTertiary", ThemeTokens.ColorTextTertiary);
            AddBrush(resources, "Brush.TextDisabled", ThemeTokens.ColorTextDisabled);
            AddBrush(resources, "Brush.Accent", ThemeTokens.ColorAccent);
            AddBrush(resources, "Brush.AccentHover", ThemeTokens.ColorAccentHover);
            AddBrush(resources, "Brush.AccentPressed", ThemeTokens.ColorAccentPressed);
            AddBrush(resources, "Brush.AccentSoft", ThemeTokens.ColorAccentSoft);
            AddBrush(resources, "Brush.AccentForeground", ThemeTokens.ColorAccentForeground);
            AddBrush(resources, "Brush.Danger", ThemeTokens.ColorDanger);
            AddBrush(resources, "Brush.Success", ThemeTokens.ColorSuccess);
            AddBrush(resources, "Brush.Warning", ThemeTokens.ColorWarning);
            AddBrush(resources, "Brush.Selection", ThemeTokens.ColorSelection);
            AddBrush(resources, "Brush.SearchBackground", ThemeTokens.ColorSearchBackground);
            AddBrush(resources, "Brush.VersionBadgeBackground", ThemeTokens.ColorVersionBadgeBackground);
            AddBrush(resources, "Brush.VersionBadgeText", ThemeTokens.ColorVersionBadgeText);
            AddBrush(resources, "Brush.AvatarBackground", ThemeTokens.ColorAvatarBackground);
            AddBrush(resources, "Brush.Transparent", ThemeTokens.ColorTransparent);

            resources["FontFamily.Default"] = new FontFamily("PingFang SC, Microsoft YaHei UI, Segoe UI, Helvetica Neue, sans-serif");
            resources["FontFamily.Mono"] = new FontFamily("SF Mono, Menlo, Consolas, monospace");

            resources["FontSize.Title"] = ThemeTokens.FontSizeTitle;
            resources["FontSize.SectionTitle"] = ThemeTokens.FontSizeSectionTitle;
            resources["FontSize.CardTitle"] = ThemeTokens.FontSizeCardTitle;
            resources["FontSize.Body"] = ThemeTokens.FontSizeBody;
            resources["FontSize.Control"] = ThemeTokens.FontSizeControl;
            resources["FontSize.Caption"] = ThemeTokens.FontSizeCaption;
            resources["FontSize.Small"] = ThemeTokens.FontSizeSmall;
            resources["FontSize.Micro"] = ThemeTokens.FontSizeMicro;

            resources["Thickness.Page"] = new Thickness(ThemeTokens.SpacingPage);
            resources["Thickness.Card"] = new Thickness(ThemeTokens.SpacingCard);
            resources["Thickness.BlockBottom"] = new Thickness(0, 0, 0, ThemeTokens.SpacingBlock);
            resources["Thickness.ItemBottom"] = new Thickness(0, 0, 0, ThemeTokens.SpacingItem);
            resources["Thickness.CaptionBottom"] = new Thickness(0, 0, 0, ThemeTokens.SpacingCaption);
            resources["Thickness.Control"] = new Thickness(ThemeTokens.SpacingControl);

            resources["CornerRadius.Card"] = new CornerRadius(ThemeTokens.CornerRadiusCard);
            resources["CornerRadius.Control"] = new CornerRadius(ThemeTokens.CornerRadiusControl);
            resources["CornerRadius.Pill"] = new CornerRadius(ThemeTokens.CornerRadiusPill);
            resources["CornerRadius.Badge"] = new CornerRadius(ThemeTokens.CornerRadiusBadge);

            resources["Size.Icon"] = ThemeTokens.SizeIcon;
            resources["Size.Control"] = ThemeTokens.SizeControl;
            resources["Size.PrimaryButton"] = ThemeTokens.SizePrimaryButton;
            return resources;
        }

        private static void AddBrush(ResourceDictionary resources, string key, string token)
        {
            resources[key] = new SolidColorBrush(Color.Parse(token));
        }
    }
}
