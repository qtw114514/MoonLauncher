using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Transformation;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Multiplayer;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class FriendInitialConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string name = value as string;
            if (string.IsNullOrWhiteSpace(name))
            {
                return "?";
            }

            string trimmed = name.Trim();
            return trimmed.Substring(0, 1).ToUpperInvariant();
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class FriendPresenceConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var friend = value as MoonLauncher.Abstractions.Multiplayer.Friend;
            if (friend != null)
            {
                if (friend.IsMlOnline)
                {
                    return L.MultiplayerUi.FriendOnline;
                }

                return friend.IsOnline ? L.MultiplayerUi.FriendXboxOnline : L.MultiplayerUi.FriendOffline;
            }

            return value is bool && (bool)value ? L.MultiplayerUi.FriendOnline : L.MultiplayerUi.FriendOffline;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class PlayerKindConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return L.MultiplayerUi.PlayerKind(value as string);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class NetPillTransformConverter : IValueConverter
    {
        // 行步进 34 = 按钮 32 高 + 2 间距
        private const double RowStep = 34;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double offset = 0;
            string section = value as string;
            if (string.Equals(section, MultiplayerSection.Lan, StringComparison.Ordinal))
            {
                offset = RowStep;
            }
            else if (string.Equals(section, MultiplayerSection.Server, StringComparison.Ordinal))
            {
                offset = RowStep * 2;
            }

            return TransformOperations.Parse("translateY(" + offset.ToString(CultureInfo.InvariantCulture) + "px)");
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
