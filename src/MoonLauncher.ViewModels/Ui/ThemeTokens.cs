using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace MoonLauncher.ViewModels.Ui
{
    public static class ThemeTokens
    {
        public static string ColorTransparent { get; private set; } = "#00000000";
        public static string ColorBackground { get; private set; } = "#FFF6F7FA";
        public static string ColorSidebar { get; private set; } = "#FFEDF0F5";
        public static string ColorSurface { get; private set; } = "#FFFFFFFF";
        public static string ColorSurfaceSubtle { get; private set; } = "#FFF3F5F9";
        public static string ColorControlHover { get; private set; } = "#FFDFE5EF";
        public static string ColorControlPressed { get; private set; } = "#FFD0D9E8";
        public static string ColorElevated { get; private set; } = "#FFFFFFFF";
        public static string ColorDialog { get; private set; } = "#FFFFFFFF";
        public static string ColorScrim { get; private set; } = "#520F172A";
        public static string ColorLogBackground { get; private set; } = "#FF14171E";
        public static string ColorLogText { get; private set; } = "#FFD8DEE9";

        public static string ColorBorder { get; private set; } = "#FFDFE4ED";
        public static string ColorLine { get; private set; } = "#FFDFE4ED";
        public static string ColorLineStrong { get; private set; } = "#FFC5CFE0";

        public static string ColorTextPrimary { get; private set; } = "#FF171C26";
        public static string ColorTextSecondary { get; private set; } = "#FF4B5565";
        public static string ColorTextTertiary { get; private set; } = "#FF687387";
        public static string ColorTextDisabled { get; private set; } = "#FF98A2B3";

        public static string ColorSuccess { get; private set; } = "#FF1F8A5B";
        public static string ColorWarning { get; private set; } = "#FFB25E09";
        public static string ColorDanger { get; private set; } = "#FFD63B43";
        public static string ColorDangerHover { get; private set; } = "#22D63B43";
        public static string ColorTypeBadgeReleaseBackground { get; private set; } = "#1A1F8A5B";
        public static string ColorTypeBadgeBetaBackground { get; private set; } = "#1AB25E09";
        public static string ColorTypeBadgeAlphaBackground { get; private set; } = "#1AD63B43";
        public static string ColorNoteWarnBackground { get; private set; } = "#1AB25E09";
        public static string ColorNoteWarnBorder { get; private set; } = "#4AB25E09";
        public static string ColorNoteWarnText { get; private set; } = "#FF8C4907";

        public static string ColorScrollBar { get; private set; } = "#2E171C26";
        public static string ColorScrollBarHover { get; private set; } = "#4D171C26";
        public static string ColorWindowShadow { get; private set; } = "#3D0F172A";
        public static string ColorPopupShadow { get; private set; } = "#2E0F172A";
        public static string ColorDrawerShadow { get; private set; } = "#290F172A";

        public static string ColorAvatarBackground { get; private set; } = "#FFE4E9F2";
        public static string ColorSwitchTrack { get; private set; } = "#FFD0D7E3";
        public static string ColorSwitchThumb { get; private set; } = "#FFFFFFFF";

        public static string ColorAccountOffline { get; private set; } = "#FF9C6639";
        public static string ColorAccountMicrosoft { get; private set; } = "#FF3B6CE3";
        public static string ColorAccountYggdrasil { get; private set; } = "#FF228E4C";

        public static string ColorCard { get { return ColorSurface; } }
        public static string ColorCardHover { get { return ColorControlHover; } }
        public static string ColorControlHoverTransparent { get { return "#00" + ColorControlHover.Substring(3); } }
        public static string ColorBorderTransparent { get { return "#00" + ColorLine.Substring(3); } }
        public static string ColorDangerTransparent { get { return "#00" + ColorDanger.Substring(3); } }
        public static string ColorControlBorder { get { return ColorBorder; } }
        public static string ColorControlTrack { get { return ColorSwitchTrack; } }
        public static string ColorBackgroundGlowPrimary { get { return ColorTransparent; } }
        public static string ColorBackgroundGlowSecondary { get { return ColorTransparent; } }
        public static string ColorTopBarBackgroundStart { get { return ColorSidebar; } }
        public static string ColorTopBarBackgroundEnd { get { return ColorSidebar; } }
        public static string ColorTopBarBackgroundCompact { get { return ColorSidebar; } }
        public static string ColorDockShadow { get { return ColorPopupShadow; } }
        public static string ColorTopBarHighlight { get { return ColorTransparent; } }
        public static string ColorAccentLineTransparent { get { return ColorTransparent; } }
        public static string ColorAccentLineSoft { get { return ColorLine; } }
        public static string ColorAccentLineStrong { get { return ColorLineStrong; } }
        public static string ColorBrandGlow { get { return ColorTransparent; } }
        public static string ColorVersionBadgeText { get { return ColorTextSecondary; } }
        public static string ColorVersionBadgeBackground { get { return ColorSurfaceSubtle; } }
        public static string ColorTabPillBorder { get { return ColorBorder; } }
        public static string ColorTabPillStart { get { return ColorSurface; } }
        public static string ColorTabPillEnd { get { return ColorSurface; } }
        public static string ColorSearchBackground { get { return ColorSurfaceSubtle; } }
        public static string ColorKeyboardBackground { get { return ColorSurfaceSubtle; } }
        public static string ColorPrimaryBorder { get { return ColorAccent; } }
        public static string ColorPrimaryPressedText { get { return ColorOnAccent; } }
        public static string ColorVersionBox { get { return ColorSurface; } }
        public static string ColorVersionRowHover { get { return ColorControlHover; } }
        public static string ColorVersionRowActiveBorder { get { return ColorAccentBorder; } }
        public static string ColorVersionBadgeBorder { get { return ColorBorder; } }
        public static string ColorVersionBadgeTextBright { get { return ColorOnAccent; } }
        public static string ColorAccountStatus { get { return ColorTextTertiary; } }
        public static string ColorRoomPickHover { get { return ColorControlHover; } }
        public static string ColorRoomState { get { return ColorTextTertiary; } }
        public static string ColorRoomText { get { return ColorTextPrimary; } }
        public static string ColorConnectionLog { get { return ColorSurfaceSubtle; } }
        public static string ColorNetworkBar { get { return ColorDialog; } }
        public static string ColorNetworkTabText { get { return ColorTextPrimary; } }
        public static string ColorPlaceholderBorder { get { return ColorAccentBorder; } }
        public static string ColorPlaceholderText { get { return ColorTextTertiary; } }
        public static string ColorPlaceholderTag { get { return ColorTextTertiary; } }
        public static string ColorMoonGradientStart { get { return ColorAccent; } }
        public static string ColorMoonGradientMiddle { get { return ColorAccent; } }
        public static string ColorMoonGradientEnd { get { return ColorAccent; } }

        public const string AccentMoonlight = "#FF3B6CE3";
        public const string AccentGrass = "#FF228E4C";
        public const string AccentEnder = "#FF6D4CE0";
        public const string AccentLava = "#FFC96414";
        public const string AccentSakura = "#FFC93B74";
        public const string AccentPrismarine = "#FF128696";
        public const string AccentRedstone = "#FFCC3B3B";
        public const string AccentObsidian = "#FF475569";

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

        public const string ThemeLightValue = "light";
        public const string ThemeDarkValue = "dark";

        private static readonly Dictionary<string, string> LightValues = SnapshotOf(typeof(ThemeTokens));
        private static readonly HashSet<string> AllowedPluginColorKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "ColorBackground",
            "ColorSidebar",
            "ColorSurface",
            "ColorSurfaceSubtle",
            "ColorElevated",
            "ColorDialog",
            "ColorBorder",
            "ColorLine",
            "ColorLineStrong",
            "ColorTextPrimary",
            "ColorTextSecondary",
            "ColorTextTertiary",
            "ColorSuccess",
            "ColorWarning",
            "ColorDanger",
        };
        private static readonly List<KeyValuePair<string, PluginThemeOverride>> PluginOverrides =
            new List<KeyValuePair<string, PluginThemeOverride>>();

        private static string _baseAccent = AccentMoonlight;
        private static string _colorAccent = AccentMoonlight;
        private static string _activeMaterial = "solid";
        private static double _effectiveCornerRadiusWidget = CornerRadiusWidget;
        private static string _colorAccentHover;
        private static string _colorAccentPressed;
        private static string _colorAccentSoft;
        private static string _colorAccentSoft2;
        private static string _colorAccentText;
        private static string _colorAccentBorder;
        private static string _colorOnAccent;
        private static string _colorSelection;
        private static string _colorFocusHalo;

        static ThemeTokens()
        {
            RecomputeAccentRoles();
        }

        public static string CurrentTheme { get; private set; } = ThemeLightValue;
        public static string ActiveMaterial { get { return _activeMaterial; } }
        public static double EffectiveCornerRadiusWidget { get { return _effectiveCornerRadiusWidget; } }

        public static string ColorAccent { get { return _colorAccent; } }
        public static string ColorAccentHover { get { return _colorAccentHover; } }
        public static string ColorAccentPressed { get { return _colorAccentPressed; } }
        public static string ColorAccentSoft { get { return _colorAccentSoft; } }
        public static string ColorAccentSoft2 { get { return _colorAccentSoft2; } }
        public static string ColorAccentText { get { return _colorAccentText; } }
        public static string ColorAccentBorder { get { return _colorAccentBorder; } }
        public static string ColorOnAccent { get { return _colorOnAccent; } }
        public static string ColorAccentForeground { get { return _colorOnAccent; } }
        public static string ColorSelection { get { return _colorSelection; } }
        public static string ColorFocusHalo { get { return _colorFocusHalo; } }
        public static string ColorInputFocusHalo { get { return _colorFocusHalo; } }

        public static event EventHandler ThemeChanged;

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

            CurrentTheme = theme;
            ReapplyBaseAndOverrides();
            NotifyThemeChanged();
            return true;
        }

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
            if (string.Equals(_baseAccent, opaque, StringComparison.Ordinal))
            {
                return;
            }

            _baseAccent = opaque;
            ReapplyBaseAndOverrides();
            NotifyThemeChanged();
        }

        public static bool ApplyPluginThemeOverride(
            string pluginId,
            string accent,
            double? cornerRadiusWidget,
            string material,
            IDictionary<string, string> colors)
        {
            if (string.IsNullOrEmpty(pluginId))
            {
                return false;
            }

            var entry = new PluginThemeOverride();
            if (!string.IsNullOrEmpty(accent))
            {
                if (!IsValidAccent(accent))
                {
                    return false;
                }

                entry.Accent = "#FF" + accent.Trim().ToUpperInvariant().Substring(1);
            }

            if (cornerRadiusWidget.HasValue)
            {
                double radius = cornerRadiusWidget.Value;
                if (double.IsNaN(radius) || double.IsInfinity(radius) || radius < 4 || radius > 28)
                {
                    return false;
                }

                entry.CornerRadiusWidget = radius;
            }

            if (!string.IsNullOrEmpty(material))
            {
                if (!string.Equals(material, "solid", StringComparison.Ordinal)
                    && !string.Equals(material, "frosted", StringComparison.Ordinal)
                    && !string.Equals(material, "liquidGlass", StringComparison.Ordinal))
                {
                    return false;
                }

                entry.Material = material;
            }

            if (colors != null)
            {
                var safeColors = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> pair in colors)
                {
                    if (!AllowedPluginColorKeys.Contains(pair.Key) || !IsValidHexColor(pair.Value))
                    {
                        continue;
                    }

                    safeColors[pair.Key] = NormalizeColorHex(pair.Value);
                }

                entry.Colors = safeColors;
            }

            RemovePluginOverrideEntry(pluginId);
            PluginOverrides.Add(new KeyValuePair<string, PluginThemeOverride>(pluginId, entry));
            ReapplyBaseAndOverrides();
            NotifyThemeChanged();
            return true;
        }

        public static bool ClearPluginThemeOverride(string pluginId)
        {
            if (string.IsNullOrEmpty(pluginId))
            {
                return false;
            }

            if (!RemovePluginOverrideEntry(pluginId))
            {
                return false;
            }

            ReapplyBaseAndOverrides();
            NotifyThemeChanged();
            return true;
        }

        public static void ClearAllPluginThemeOverrides()
        {
            if (PluginOverrides.Count == 0)
            {
                return;
            }

            PluginOverrides.Clear();
            ReapplyBaseAndOverrides();
            NotifyThemeChanged();
        }

        private static bool RemovePluginOverrideEntry(string pluginId)
        {
            for (int i = PluginOverrides.Count - 1; i >= 0; i--)
            {
                if (string.Equals(PluginOverrides[i].Key, pluginId, StringComparison.Ordinal))
                {
                    PluginOverrides.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        private static void ReapplyBaseAndOverrides()
        {
            Dictionary<string, string> source = CurrentTheme == ThemeDarkValue
                ? SnapshotOf(typeof(ClassicDarkTokens))
                : LightValues;
            ApplyValues(source);
            _colorAccent = _baseAccent;
            _activeMaterial = "solid";
            _effectiveCornerRadiusWidget = CornerRadiusWidget;

            for (int i = 0; i < PluginOverrides.Count; i++)
            {
                PluginThemeOverride ov = PluginOverrides[i].Value;
                if (ov.Colors != null && ov.Colors.Count > 0)
                {
                    ApplyValues(ov.Colors);
                }

                if (!string.IsNullOrEmpty(ov.Accent))
                {
                    _colorAccent = ov.Accent;
                }

                if (ov.CornerRadiusWidget.HasValue)
                {
                    _effectiveCornerRadiusWidget = ov.CornerRadiusWidget.Value;
                }

                if (!string.IsNullOrEmpty(ov.Material))
                {
                    _activeMaterial = ov.Material;
                }
            }

            RecomputeAccentRoles();
        }

        private static bool IsValidHexColor(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            string trimmed = value.Trim();
            if ((trimmed.Length != 7 && trimmed.Length != 9) || trimmed[0] != '#')
            {
                return false;
            }

            for (int i = 1; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                {
                    return false;
                }
            }

            return true;
        }

        private static string NormalizeColorHex(string value)
        {
            string trimmed = value.Trim().ToUpperInvariant();
            return trimmed.Length == 7 ? "#FF" + trimmed.Substring(1) : trimmed;
        }

        private sealed class PluginThemeOverride
        {
            public string Accent;
            public double? CornerRadiusWidget;
            public string Material;
            public Dictionary<string, string> Colors;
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

        private static void NotifyThemeChanged()
        {
            var handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        private static void RecomputeAccentRoles()
        {
            string rgb = _colorAccent.Substring(3);
            int r = ParseChannel(rgb.Substring(0, 2));
            int g = ParseChannel(rgb.Substring(2, 2));
            int b = ParseChannel(rgb.Substring(4, 2));
            bool isDark = CurrentTheme == ThemeDarkValue;

            _colorAccentHover = isDark
                ? MixRgb(r, g, b, 255, 255, 255, 0.12)
                : MixRgb(r, g, b, 0, 0, 0, 0.10);
            _colorAccentPressed = "#FF" + ScaleChannel(r) + ScaleChannel(g) + ScaleChannel(b);
            _colorAccentSoft = isDark
                ? MixRgb(27, 31, 39, r, g, b, 0.22)
                : MixRgb(255, 255, 255, r, g, b, 0.12);
            _colorAccentSoft2 = isDark
                ? MixRgb(27, 31, 39, r, g, b, 0.32)
                : MixRgb(255, 255, 255, r, g, b, 0.19);
            string initialAccentText = isDark
                ? MixRgb(r, g, b, 255, 255, 255, 0.34)
                : MixRgb(r, g, b, 11, 18, 32, 0.28);
            _colorAccentText = EnsureReadableAccentText(initialAccentText, isDark);
            _colorAccentBorder = isDark
                ? MixRgb(39, 44, 55, r, g, b, 0.52)
                : MixRgb(223, 228, 237, r, g, b, 0.48);
            _colorOnAccent = ComputeOnAccent(r, g, b);
            _colorSelection = "#38" + rgb;
            _colorFocusHalo = "#33" + rgb;
        }

        private static string ComputeOnAccent(int r, int g, int b)
        {
            const double minimumContrast = 4.55;
            bool whiteReadable = ContrastRatio(r, g, b, 255, 255, 255) >= minimumContrast;
            bool inkReadable = ContrastRatio(r, g, b, 17, 21, 30) >= minimumContrast;
            if (whiteReadable && (ComputeRelativeLuminance(r, g, b) <= 0.42 || !inkReadable))
            {
                return "#FFFFFFFF";
            }

            return inkReadable ? "#FF11151E" : "#FF000000";
        }

        private static string EnsureReadableAccentText(string initialHex, bool isDark)
        {
            const double minimumContrast = 4.55;
            int r;
            int g;
            int b;
            ParseRgb(initialHex, out r, out g, out b);
            if (ContrastRatio(r, g, b, BackgroundChannels(ColorSurface)) >= minimumContrast
                && ContrastRatio(r, g, b, BackgroundChannels(ColorBackground)) >= minimumContrast
                && ContrastRatio(r, g, b, BackgroundChannels(_colorAccentSoft)) >= minimumContrast)
            {
                return initialHex;
            }

            int target = isDark ? 255 : 0;
            double low = 0;
            double high = 1;
            int bestR = target;
            int bestG = target;
            int bestB = target;
            for (int i = 0; i < 32; i++)
            {
                double mid = (low + high) * 0.5;
                int mr = ClampByte((int)Math.Round(r + (target - r) * mid));
                int mg = ClampByte((int)Math.Round(g + (target - g) * mid));
                int mb = ClampByte((int)Math.Round(b + (target - b) * mid));
                if (ContrastRatio(mr, mg, mb, BackgroundChannels(ColorSurface)) >= minimumContrast
                    && ContrastRatio(mr, mg, mb, BackgroundChannels(ColorBackground)) >= minimumContrast
                    && ContrastRatio(mr, mg, mb, BackgroundChannels(_colorAccentSoft)) >= minimumContrast)
                {
                    bestR = mr;
                    bestG = mg;
                    bestB = mb;
                    high = mid;
                }
                else
                {
                    low = mid;
                }
            }

            return "#FF"
                + bestR.ToString("X2", CultureInfo.InvariantCulture)
                + bestG.ToString("X2", CultureInfo.InvariantCulture)
                + bestB.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static int[] BackgroundChannels(string hex)
        {
            int r;
            int g;
            int b;
            ParseRgb(hex, out r, out g, out b);
            return new[] { r, g, b };
        }

        private static double ContrastRatio(int r, int g, int b, int[] background)
        {
            double foregroundLuminance = ComputeRelativeLuminance(r, g, b);
            double backgroundLuminance = ComputeRelativeLuminance(background[0], background[1], background[2]);
            return (Math.Max(foregroundLuminance, backgroundLuminance) + 0.05)
                / (Math.Min(foregroundLuminance, backgroundLuminance) + 0.05);
        }

        private static double ContrastRatio(int r1, int g1, int b1, int r2, int g2, int b2)
        {
            double l1 = ComputeRelativeLuminance(r1, g1, b1);
            double l2 = ComputeRelativeLuminance(r2, g2, b2);
            return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
        }

        private static void ParseRgb(string hex, out int r, out int g, out int b)
        {
            int offset = hex.Length == 9 ? 3 : 1;
            r = ParseChannel(hex.Substring(offset, 2));
            g = ParseChannel(hex.Substring(offset + 2, 2));
            b = ParseChannel(hex.Substring(offset + 4, 2));
        }

        private static double ComputeRelativeLuminance(int r, int g, int b)
        {
            return 0.2126 * ToLinear(r) + 0.7152 * ToLinear(g) + 0.0722 * ToLinear(b);
        }

        private static double ToLinear(int channel)
        {
            double s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        private static string MixRgb(int r1, int g1, int b1, int r2, int g2, int b2, double weight2)
        {
            int r = ClampByte((int)Math.Round(r1 + (r2 - r1) * weight2));
            int g = ClampByte((int)Math.Round(g1 + (g2 - g1) * weight2));
            int b = ClampByte((int)Math.Round(b1 + (b2 - b1) * weight2));
            return "#FF"
                + r.ToString("X2", CultureInfo.InvariantCulture)
                + g.ToString("X2", CultureInfo.InvariantCulture)
                + b.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static int ClampByte(int value)
        {
            if (value < 0)
            {
                return 0;
            }

            return value > 255 ? 255 : value;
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
                    && properties[i].CanRead
                    && properties[i].CanWrite)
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

        private static int ParseChannel(string value)
        {
            return int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        private static string ScaleChannel(int value)
        {
            return ((int)Math.Floor(value * 0.78 + 0.5)).ToString("X2", CultureInfo.InvariantCulture);
        }

        public const double CornerRadiusControl = 6;
        public const double CornerRadiusCard = 10;
        public const double CornerRadiusModal = 12;
        public const double CornerRadiusWidget = 16;

        public const double CornerRadiusWindow = 10;
        public const double CornerRadiusNested = 8;
        public const double CornerRadiusButton = CornerRadiusControl;
        public const double CornerRadiusIconButton = CornerRadiusControl;
        public const double CornerRadiusDock = CornerRadiusControl;
        public const double CornerRadiusPill = 999;
        public const double CornerRadiusTabs = 8;
        public const double CornerRadiusTab = CornerRadiusControl;
        public const double CornerRadiusSearch = CornerRadiusControl;
        public const double CornerRadiusBadge = 5;
        public const double CornerRadiusListRow = CornerRadiusControl;
        public const double CornerRadiusProgress = 4;
        public const double CornerRadiusSwitch = 10;
        public const double CornerRadiusToast = 8;
        public const double CornerRadiusNetworkBar = 10;
        public const double CornerRadiusNetworkTab = CornerRadiusControl;
        public const double CornerRadiusAccount = CornerRadiusCard;
        public const double CornerRadiusVersionBox = CornerRadiusCard;
        public const double CornerRadiusPlay = 8;
        public const double CornerRadiusGhostButton = CornerRadiusControl;
        public const double CornerRadiusNewsCard = CornerRadiusCard;
        public const double CornerRadiusAccountSkin = 6;
        public const double CornerRadiusVersionIcon = 6;
        public const double CornerRadiusMenu = 10;
        public const double CornerRadiusFullPill = 999;

        public const double SizeTopBar = 52;
        public const double SizeWindowMargin = 14;
        public const double SizeWindowBorder = 1;
        public const double SizeControl = 34;
        public const double SizeControlSmall = 30;
        public const double SizePrimaryButton = 40;
        public const double SizeIconButton = 32;
        public const double SizeIcon = 16;
        public const double SizeButtonIcon = 14;
        public const double SizeDockIcon = 16;
        public const double SizeSearchIcon = 14;
        public const double SizeSearchWidth = 112;
        public const double SizeSearchFocusWidth = 112;
        public const double SizeSearchHeight = 30;
        public const double SizeTabWidth = 64;
        public const double SizeTabHeight = 30;
        public const double SizeTabPadding = 14;
        public const double SizeAccountMore = 28;
        public const double SizeVersionIcon = 28;
        public const double SizeVersionGear = 26;
        public const double SizeListHeadSearch = 30;
        public const double SizeAccountSkin = 36;
        public const double SizeDockButton = 32;
        public const double SizeDockIconDesign = 16;
        public const double SizeWindowControl = 30;
        public const double SizeSwitchWidth = 36;
        public const double SizeSwitchHeight = 20;
        public const double SizeSwitchThumb = 16;
        public const double SizeSwitchTravel = 16;
        public const double SizeProgress = 4;
        public const double SizeScrollBar = 6;
        public const double SizeStatusDot = 6;
        public const double SizeListRow = 44;
        public const double SizeCardHeaderHeight = 42;
        public const double SizeAvatar = 36;
        public const double SizeAccountCard = 56;
        public const double SizeBadge = 28;
        public const double SizeDock = 32;
        public const double SizeNetworkTab = 32;
        public const double SizeNetworkTabExpanded = 112;
        public const double SizeToastMaxWidth = 560;
        public const double SizeTaskDrawer = 392;
        public const double SizeModal = 680;
        public const double SizeModalSmall = 440;

        public const double SpacingPage = 20;
        public const double SpacingPanelTop = 16;
        public const double SpacingCard = 16;
        public const double SpacingNested = 12;
        public const double SpacingItem = 8;
        public const double SpacingCaption = 4;
        public const double SpacingControl = 12;
        public const double SpacingButtonHorizontal = 12;
        public const double SpacingButtonVertical = 6;
        public const double SpacingSmallButtonHorizontal = 10;
        public const double SpacingSmallButtonVertical = 4;
        public const double SpacingIconGap = 7;
        public const double SpacingBlock = 16;
        public const double SpacingSectionTitle = 8;
        public const double SpacingListRow = 2;
        public const double SpacingToastHorizontal = 16;
        public const double SpacingToastVertical = 9;

        public const double FontSizeTitle = 20;
        public const double FontSizeSectionTitle = 15;
        public const double FontSizeCardTitle = 14;
        public const double FontSizeBody = 13.5;
        public const double FontSizeControl = 13;
        public const double FontSizeCaption = 12;
        public const double FontSizeSmall = 12;
        public const double FontSizeMicro = 11;
        public const double FontSizeTiny = 11;
        public const double FontSizeButtonSmall = 12.5;
        public const double FontSizeBrand = 14;
        public const double FontSizeAccountName = 13.5;
        public const string FontFamily = "PingFang SC, Microsoft YaHei UI, Segoe UI, Helvetica Neue, sans-serif";
        public const string FontFamilyMono = "SF Mono, Menlo, Consolas, monospace";

        public const double NotificationSeconds = 2.8;
        public const double ToastSeconds = NotificationSeconds;
        public const double DurationMicroSeconds = 0.12;
        public const double DurationPressSeconds = 0.3;
        public const double DurationControlSeconds = 0.16;
        public const double DurationColorSeconds = 0.12;
        public const double DurationFeedbackSeconds = 0.34;
        public const double DurationDialogSeconds = 0.38;
        public const double DurationDialogExitSeconds = 0.26;
        public const double DurationDrawerSeconds = 0.42;
        public const double DurationTransitionSeconds = 0.15;
        public const double DurationPageExitSeconds = 0.15;
        public const double DurationPanelSeconds = 0.2;
        public const double DurationTabPillSeconds = 0.34;
        public const double DurationSearchWidthSeconds = 0.18;
        public const double DurationMenuSeconds = 0.16;
        public const double DurationGearSeconds = 0.34;
        public const double SpringResponsePressSeconds = 0.28;
        public const double SpringDampingPress = 0.72;
        public const double SpringResponseStandardSeconds = 0.42;
        public const double SpringDampingStandard = 0.86;
        public const double SpringResponseDrawerSeconds = 0.46;
        public const double SpringDampingDrawer = 0.86;
        public const double SpringResponsePageSeconds = 0.38;
        public const double SpringDampingPage = 0.96;
        public const double SpringResponseExitSeconds = 0.28;
        public const double SpringDampingExit = 0.92;
        public const double SpringResponseScrollSeconds = 0.4;
        public const double SpringDampingScroll = 0.95;
        public const double PageParallaxExitFraction = 0.28;
        public const double PageDimMaxOpacity = 0.18;
        public const double DialogEnterOffsetY = 16;
        public const double DialogExitOffsetY = 12;
        public const double WheelLinePixels = 56;
        public const double WheelImpulsePixels = 3.2;
        public const double WheelSmoothTimeConstantSeconds = 0.085;
        public const double EaseControlX1 = 0.2;
        public const double EaseControlY1 = 0;
        public const double EaseControlX2 = 0;
        public const double EaseControlY2 = 1;
        public const double EaseSpringX1 = 0.34;
        public const double EaseSpringY1 = 1.45;
        public const double EaseSpringX2 = 0.64;
        public const double EaseSpringY2 = 1;
    }
}
