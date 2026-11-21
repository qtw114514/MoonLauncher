using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class VersionLoaderLetterConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is VersionLoader))
            {
                return "?";
            }

            switch ((VersionLoader)value)
            {
                case VersionLoader.Forge:
                    return "F";
                case VersionLoader.NeoForge:
                    return "N";
                case VersionLoader.Fabric:
                    return "F";
                case VersionLoader.Quilt:
                    return "Q";
                case VersionLoader.OptiFine:
                    return "O";
                default:
                    return "V";
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class VersionLoaderBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = "Brush.VersionIconVanilla";
            if (value is VersionLoader)
            {
                switch ((VersionLoader)value)
                {
                    case VersionLoader.Forge:
                        key = "Brush.VersionIconForge";
                        break;
                    case VersionLoader.NeoForge:
                        key = "Brush.VersionIconNeoForge";
                        break;
                    case VersionLoader.Fabric:
                        key = "Brush.VersionIconFabric";
                        break;
                    case VersionLoader.Quilt:
                        key = "Brush.VersionIconFabric";
                        break;
                    case VersionLoader.OptiFine:
                        key = "Brush.VersionIconOptiFine";
                        break;
                }
            }

            Application app = Application.Current;
            if (app == null)
            {
                return Brushes.Transparent;
            }

            object resolved;
            if (app.Resources.TryGetResource(key, app.ActualThemeVariant, out resolved) && resolved is IBrush brush)
            {
                return brush;
            }

            return Brushes.Transparent;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class VersionLoaderLabelConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is VersionLoader))
            {
                return string.Empty;
            }

            switch ((VersionLoader)value)
            {
                case VersionLoader.Forge:
                    return L.Versions.LoaderForge;
                case VersionLoader.NeoForge:
                    return L.Versions.LoaderNeoForge;
                case VersionLoader.Fabric:
                    return L.Versions.LoaderFabric;
                case VersionLoader.Quilt:
                    return L.Versions.LoaderQuilt;
                case VersionLoader.OptiFine:
                    return L.Versions.LoaderOptiFine;
                default:
                    return L.Versions.VanillaLabel;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class VersionNameConverter : IMultiValueConverter
    {
        public object Convert(IList<object> values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values == null || values.Count < 2)
            {
                return string.Empty;
            }

            string id = values[0] as string ?? string.Empty;
            string loader = new VersionLoaderLabelConverter().Convert(values[1], typeof(string), null, culture) as string
                ?? string.Empty;
            if (id.Length == 0)
            {
                return loader;
            }

            return loader.Length == 0 ? id : id + " · " + loader;
        }
    }

    public sealed class HeroHeightConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double width = value is double ? (double)value : 0;
            double height = width * 6.6 / 16.0;
            if (height < 280)
            {
                return 280.0;
            }

            return height > 440 ? 440.0 : height;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
