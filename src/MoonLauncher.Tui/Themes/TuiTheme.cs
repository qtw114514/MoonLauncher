using System;
using System.Globalization;
using MoonLauncher.ViewModels.Ui;
using Terminal.Gui;
using TuiAttribute = Terminal.Gui.Attribute;

namespace MoonLauncher.Tui.Themes
{
    internal static class TuiTheme
    {
        public static ColorScheme Canvas { get; private set; }
        public static ColorScheme TopBar { get; private set; }
        public static ColorScheme Sidebar { get; private set; }
        public static ColorScheme Card { get; private set; }
        public static ColorScheme SubtleCard { get; private set; }
        public static ColorScheme PrimaryButton { get; private set; }
        public static ColorScheme SecondaryButton { get; private set; }
        public static ColorScheme DangerButton { get; private set; }
        public static ColorScheme ActiveTab { get; private set; }
        public static ColorScheme InactiveTab { get; private set; }
        public static ColorScheme Input { get; private set; }
        public static ColorScheme List { get; private set; }
        public static ColorScheme Muted { get; private set; }
        public static ColorScheme MutedCanvas { get; private set; }
        public static ColorScheme MutedSidebar { get; private set; }
        public static ColorScheme AccentLabel { get; private set; }
        public static ColorScheme SuccessLabel { get; private set; }
        public static ColorScheme WarningLabel { get; private set; }
        public static ColorScheme DangerLabel { get; private set; }
        public static ColorScheme Log { get; private set; }
        public static ColorScheme Dialog { get; private set; }
        public static ColorScheme Toast { get; private set; }
        public static ColorScheme ToastWarning { get; private set; }
        public static ColorScheme StatusBar { get; private set; }

        static TuiTheme()
        {
            Refresh();
        }

        public static void Refresh()
        {
            Color bg = ParseColor(ThemeTokens.ColorBackground);
            Color sidebar = ParseColor(ThemeTokens.ColorSidebar);
            Color surface = ParseColor(ThemeTokens.ColorSurface);
            Color subtle = ParseColor(ThemeTokens.ColorSurfaceSubtle);
            Color hover = ParseColor(ThemeTokens.ColorControlHover);
            Color dialogBg = ParseColor(ThemeTokens.ColorDialog);
            Color logBg = ParseColor(ThemeTokens.ColorLogBackground);
            Color logFg = ParseColor(ThemeTokens.ColorLogText);

            Color textPrimary = ParseColor(ThemeTokens.ColorTextPrimary);
            Color textSecondary = ParseColor(ThemeTokens.ColorTextSecondary);
            Color textTertiary = ParseColor(ThemeTokens.ColorTextTertiary);
            Color textDisabled = ParseColor(ThemeTokens.ColorTextDisabled);

            Color accent = ParseColor(ThemeTokens.ColorAccent);
            Color accentHover = ParseColor(ThemeTokens.ColorAccentHover);
            Color accentSoft = ParseColor(ThemeTokens.ColorAccentSoft);
            Color accentSoft2 = ParseColor(ThemeTokens.ColorAccentSoft2);
            Color accentText = ParseColor(ThemeTokens.ColorAccentText);
            Color onAccent = ParseColor(ThemeTokens.ColorOnAccent);

            Color success = ParseColor(ThemeTokens.ColorSuccess);
            Color warning = ParseColor(ThemeTokens.ColorWarning);
            Color danger = ParseColor(ThemeTokens.ColorDanger);
            Color warnBg = ParseColor(ThemeTokens.ColorNoteWarnBackground);
            Color warnText = ParseColor(ThemeTokens.ColorNoteWarnText);

            Canvas = MakeScheme(
                new TuiAttribute(textPrimary, bg),
                new TuiAttribute(textPrimary, hover),
                new TuiAttribute(accentText, bg),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, bg));

            TopBar = MakeScheme(
                new TuiAttribute(textPrimary, sidebar),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(accentText, sidebar),
                new TuiAttribute(onAccent, accentHover),
                new TuiAttribute(textDisabled, sidebar));

            Sidebar = MakeScheme(
                new TuiAttribute(textPrimary, sidebar),
                new TuiAttribute(accentText, accentSoft),
                new TuiAttribute(accentText, sidebar),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, sidebar));

            Card = MakeScheme(
                new TuiAttribute(textPrimary, surface),
                new TuiAttribute(textPrimary, hover),
                new TuiAttribute(accentText, surface),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, surface));

            SubtleCard = MakeScheme(
                new TuiAttribute(textSecondary, subtle),
                new TuiAttribute(textPrimary, hover),
                new TuiAttribute(accentText, subtle),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, subtle));

            PrimaryButton = MakeScheme(
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(onAccent, accentHover),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(onAccent, accentHover),
                new TuiAttribute(textDisabled, subtle));

            SecondaryButton = MakeScheme(
                new TuiAttribute(textPrimary, subtle),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(accentText, subtle),
                new TuiAttribute(onAccent, accentHover),
                new TuiAttribute(textDisabled, subtle));

            DangerButton = MakeScheme(
                new TuiAttribute(danger, subtle),
                new TuiAttribute(onAccent, danger),
                new TuiAttribute(danger, subtle),
                new TuiAttribute(onAccent, danger),
                new TuiAttribute(textDisabled, subtle));

            ActiveTab = MakeScheme(
                new TuiAttribute(accentText, accentSoft),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(accentText, accentSoft2),
                new TuiAttribute(onAccent, accentHover),
                new TuiAttribute(textDisabled, sidebar));

            InactiveTab = MakeScheme(
                new TuiAttribute(textSecondary, sidebar),
                new TuiAttribute(textPrimary, hover),
                new TuiAttribute(accentText, sidebar),
                new TuiAttribute(textPrimary, hover),
                new TuiAttribute(textDisabled, sidebar));

            Input = MakeScheme(
                new TuiAttribute(textPrimary, subtle),
                new TuiAttribute(textPrimary, surface),
                new TuiAttribute(accentText, subtle),
                new TuiAttribute(accentText, surface),
                new TuiAttribute(textDisabled, subtle));

            List = MakeScheme(
                new TuiAttribute(textPrimary, surface),
                new TuiAttribute(accentText, accentSoft),
                new TuiAttribute(accentText, surface),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, surface));

            Muted = MakeScheme(
                new TuiAttribute(textTertiary, surface),
                new TuiAttribute(textSecondary, surface),
                new TuiAttribute(accentText, surface),
                new TuiAttribute(accentText, surface),
                new TuiAttribute(textDisabled, surface));

            MutedCanvas = MakeScheme(
                new TuiAttribute(textTertiary, bg),
                new TuiAttribute(textSecondary, bg),
                new TuiAttribute(accentText, bg),
                new TuiAttribute(accentText, bg),
                new TuiAttribute(textDisabled, bg));

            MutedSidebar = MakeScheme(
                new TuiAttribute(textTertiary, sidebar),
                new TuiAttribute(textSecondary, sidebar),
                new TuiAttribute(accentText, sidebar),
                new TuiAttribute(accentText, sidebar),
                new TuiAttribute(textDisabled, sidebar));

            AccentLabel = MakeScheme(
                new TuiAttribute(accentText, surface),
                new TuiAttribute(accentText, accentSoft),
                new TuiAttribute(accentText, surface),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, surface));

            SuccessLabel = MakeScheme(
                new TuiAttribute(success, surface),
                new TuiAttribute(success, surface),
                new TuiAttribute(success, surface),
                new TuiAttribute(success, surface),
                new TuiAttribute(textDisabled, surface));

            WarningLabel = MakeScheme(
                new TuiAttribute(warnText, warnBg),
                new TuiAttribute(warning, warnBg),
                new TuiAttribute(warning, warnBg),
                new TuiAttribute(warning, warnBg),
                new TuiAttribute(textDisabled, surface));

            DangerLabel = MakeScheme(
                new TuiAttribute(danger, surface),
                new TuiAttribute(danger, surface),
                new TuiAttribute(danger, surface),
                new TuiAttribute(danger, surface),
                new TuiAttribute(textDisabled, surface));

            Log = MakeScheme(
                new TuiAttribute(logFg, logBg),
                new TuiAttribute(logFg, logBg),
                new TuiAttribute(accentText, logBg),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, logBg));

            Dialog = MakeScheme(
                new TuiAttribute(textPrimary, dialogBg),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(accentText, dialogBg),
                new TuiAttribute(onAccent, accentHover),
                new TuiAttribute(textDisabled, dialogBg));

            Toast = MakeScheme(
                new TuiAttribute(textPrimary, dialogBg),
                new TuiAttribute(textPrimary, dialogBg),
                new TuiAttribute(accentText, dialogBg),
                new TuiAttribute(accentText, dialogBg),
                new TuiAttribute(textDisabled, dialogBg));

            ToastWarning = MakeScheme(
                new TuiAttribute(warning, dialogBg),
                new TuiAttribute(warning, dialogBg),
                new TuiAttribute(warning, dialogBg),
                new TuiAttribute(warning, dialogBg),
                new TuiAttribute(textDisabled, dialogBg));

            StatusBar = MakeScheme(
                new TuiAttribute(textSecondary, sidebar),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(accentText, sidebar),
                new TuiAttribute(onAccent, accentHover),
                new TuiAttribute(textDisabled, sidebar));

            ApplyGlobalSchemes();
        }

        private static void ApplyGlobalSchemes()
        {
            Colors.ColorSchemes["Base"] = Canvas;
            Colors.ColorSchemes["TopLevel"] = Canvas;
            Colors.ColorSchemes["Dialog"] = Dialog;
            Colors.ColorSchemes["Menu"] = StatusBar;
            Colors.ColorSchemes["Error"] = DangerButton;
        }

        private static ColorScheme MakeScheme(
            TuiAttribute normal,
            TuiAttribute focus,
            TuiAttribute hotNormal,
            TuiAttribute hotFocus,
            TuiAttribute disabled)
        {
            return new ColorScheme(normal, focus, hotNormal, hotFocus, disabled);
        }

        public static Color ParseColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return Color.White;
            }

            string trimmed = hex.Trim();
            if (trimmed[0] == '#')
            {
                trimmed = trimmed.Substring(1);
            }

            if (trimmed.Length == 8)
            {
                trimmed = trimmed.Substring(2);
            }

            if (trimmed.Length != 6)
            {
                return Color.White;
            }

            int r = int.Parse(trimmed.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int g = int.Parse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int b = int.Parse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new Color(r, g, b);
        }
    }
}
