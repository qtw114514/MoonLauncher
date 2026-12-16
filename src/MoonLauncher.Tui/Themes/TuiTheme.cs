using System;
using System.Globalization;
using MoonLauncher.ViewModels.Ui;
using Terminal.Gui;
using TuiAttribute = Terminal.Gui.Attribute;

namespace MoonLauncher.Tui.Themes
{
    internal static class TuiTheme
    {
        public static bool UseTrueColor { get; private set; }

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
        public static ColorScheme AccentCanvas { get; private set; }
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
            UseTrueColor = DetectTrueColorSupport();
            Refresh();
        }

        public static bool DetectTrueColorSupport()
        {
            string termProgram = Environment.GetEnvironmentVariable("TERM_PROGRAM") ?? string.Empty;
            if (string.Equals(termProgram, "Apple_Terminal", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string colorTerm = Environment.GetEnvironmentVariable("COLORTERM") ?? string.Empty;
            if (colorTerm.IndexOf("truecolor", StringComparison.OrdinalIgnoreCase) >= 0
                || colorTerm.IndexOf("24bit", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KITTY_WINDOW_ID"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KONSOLE_VERSION"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GHOSTTY_RESOURCES_DIR"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEZTERM_EXECUTABLE")))
            {
                return true;
            }

            if (string.Equals(termProgram, "iTerm.app", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "WezTerm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "vscode", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "Hyper", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "Tabby", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "Alacritty", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "kitty", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "ghostty", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "WarpTerminal", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "rio", StringComparison.OrdinalIgnoreCase)
                || string.Equals(termProgram, "Mintty", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string term = Environment.GetEnvironmentVariable("TERM") ?? string.Empty;
            if (term.IndexOf("truecolor", StringComparison.OrdinalIgnoreCase) >= 0
                || term.IndexOf("24bit", StringComparison.OrdinalIgnoreCase) >= 0
                || term.IndexOf("direct", StringComparison.OrdinalIgnoreCase) >= 0
                || term.IndexOf("kitty", StringComparison.OrdinalIgnoreCase) >= 0
                || term.IndexOf("alacritty", StringComparison.OrdinalIgnoreCase) >= 0
                || term.IndexOf("ghostty", StringComparison.OrdinalIgnoreCase) >= 0
                || term.IndexOf("wezterm", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        public static void ConfigureDriverColorMode()
        {
            UseTrueColor = DetectTrueColorSupport();
            Application.Force16Colors = !UseTrueColor;
        }

        public static void SyncAfterDriverInit()
        {
            bool driverSupportsTrueColor = Application.Driver != null && Application.Driver.SupportsTrueColor;
            UseTrueColor = DetectTrueColorSupport() && driverSupportsTrueColor;
            Application.Force16Colors = !UseTrueColor;
            if (Application.Driver != null)
            {
                Application.Driver.Force16Colors = !UseTrueColor;
            }

            Refresh();
        }

        public static void Refresh()
        {
            if (UseTrueColor)
            {
                BuildTrueColorSchemes();
            }
            else
            {
                BuildPalette16Schemes();
            }

            ApplyGlobalSchemes();
        }

        private static void BuildTrueColorSchemes()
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
            Color warnBg = ParseColorOver(ThemeTokens.ColorNoteWarnBackground, surface);
            Color warnText = ParseColor(ThemeTokens.ColorNoteWarnText);

            AssignSchemes(
                bg,
                sidebar,
                surface,
                subtle,
                hover,
                dialogBg,
                logBg,
                logFg,
                textPrimary,
                textSecondary,
                textTertiary,
                textDisabled,
                accent,
                accentHover,
                accentSoft,
                accentSoft2,
                accentText,
                onAccent,
                success,
                warning,
                danger,
                warnBg,
                warnText);
        }

        private static void BuildPalette16Schemes()
        {
            bool isDark = ThemeTokens.CurrentTheme == ThemeTokens.ThemeDarkValue;
            Color accentRgb = ParseColor(ThemeTokens.ColorAccent);
            (Color darkAccent, Color brightAccent) = MapAccent16(accentRgb);

            if (isDark)
            {
                AssignSchemes(
                    bg: Color.Black,
                    sidebar: Color.Black,
                    surface: Color.Black,
                    subtle: Color.Black,
                    hover: Color.DarkGray,
                    dialogBg: Color.Black,
                    logBg: Color.Black,
                    logFg: Color.Gray,
                    textPrimary: Color.White,
                    textSecondary: Color.Gray,
                    textTertiary: Color.DarkGray,
                    textDisabled: Color.DarkGray,
                    accent: darkAccent,
                    accentHover: brightAccent,
                    accentSoft: Color.DarkGray,
                    accentSoft2: darkAccent,
                    accentText: brightAccent,
                    onAccent: Color.White,
                    success: Color.BrightGreen,
                    warning: Color.BrightYellow,
                    danger: Color.BrightRed,
                    warnBg: Color.Black,
                    warnText: Color.BrightYellow);
            }
            else
            {
                AssignSchemes(
                    bg: Color.White,
                    sidebar: Color.Gray,
                    surface: Color.White,
                    subtle: Color.Gray,
                    hover: Color.DarkGray,
                    dialogBg: Color.White,
                    logBg: Color.Black,
                    logFg: Color.White,
                    textPrimary: Color.Black,
                    textSecondary: Color.DarkGray,
                    textTertiary: Color.DarkGray,
                    textDisabled: Color.Gray,
                    accent: darkAccent,
                    accentHover: darkAccent,
                    accentSoft: Color.Gray,
                    accentSoft2: darkAccent,
                    accentText: darkAccent,
                    onAccent: Color.White,
                    success: Color.Green,
                    warning: Color.Yellow,
                    danger: Color.Red,
                    warnBg: Color.White,
                    warnText: Color.Yellow);
            }
        }

        private static (Color DarkAccent, Color BrightAccent) MapAccent16(Color rgb)
        {
            int r = rgb.R;
            int g = rgb.G;
            int b = rgb.B;
            int max = Math.Max(r, Math.Max(g, b));
            int min = Math.Min(r, Math.Min(g, b));
            if (max - min < 32)
            {
                return (Color.DarkGray, Color.White);
            }

            if (r >= g && r >= b)
            {
                if (g > b + 35)
                {
                    return (Color.Yellow, Color.BrightYellow);
                }

                if (b > g + 25)
                {
                    return (Color.Magenta, Color.BrightMagenta);
                }

                return (Color.Red, Color.BrightRed);
            }

            if (g >= r && g >= b)
            {
                if (b > r + 40)
                {
                    return (Color.Cyan, Color.BrightCyan);
                }

                return (Color.Green, Color.BrightGreen);
            }

            if (r > g + 35)
            {
                return (Color.Magenta, Color.BrightMagenta);
            }

            if (g > r + 40)
            {
                return (Color.Cyan, Color.BrightCyan);
            }

            return (Color.Blue, Color.BrightCyan);
        }

        private static void AssignSchemes(
            Color bg,
            Color sidebar,
            Color surface,
            Color subtle,
            Color hover,
            Color dialogBg,
            Color logBg,
            Color logFg,
            Color textPrimary,
            Color textSecondary,
            Color textTertiary,
            Color textDisabled,
            Color accent,
            Color accentHover,
            Color accentSoft,
            Color accentSoft2,
            Color accentText,
            Color onAccent,
            Color success,
            Color warning,
            Color danger,
            Color warnBg,
            Color warnText)
        {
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

            AccentCanvas = MakeScheme(
                new TuiAttribute(accentText, bg),
                new TuiAttribute(accentText, accentSoft),
                new TuiAttribute(accentText, bg),
                new TuiAttribute(onAccent, accent),
                new TuiAttribute(textDisabled, bg));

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

        public static Color ParseColorOver(string hex, Color backdrop)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return backdrop;
            }

            string trimmed = hex.Trim();
            if (trimmed[0] == '#')
            {
                trimmed = trimmed.Substring(1);
            }

            if (trimmed.Length == 6)
            {
                return ParseColor(hex);
            }

            if (trimmed.Length != 8)
            {
                return backdrop;
            }

            int a = int.Parse(trimmed.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int r = int.Parse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int g = int.Parse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int b = int.Parse(trimmed.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            double alpha = a / 255.0;
            int outR = (int)Math.Round(backdrop.R + (r - backdrop.R) * alpha);
            int outG = (int)Math.Round(backdrop.G + (g - backdrop.G) * alpha);
            int outB = (int)Math.Round(backdrop.B + (b - backdrop.B) * alpha);
            return new Color(outR, outG, outB);
        }
    }
}
