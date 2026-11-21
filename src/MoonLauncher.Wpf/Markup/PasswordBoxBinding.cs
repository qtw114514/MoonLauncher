using System.Windows;
using System.Windows.Controls;

namespace MoonLauncher.Wpf.Markup
{
    public static class PasswordBoxBinding
    {
        public static readonly DependencyProperty PasswordProperty = DependencyProperty.RegisterAttached(
            "Password",
            typeof(string),
            typeof(PasswordBoxBinding),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPasswordChanged));

        private static readonly DependencyProperty UpdatingProperty = DependencyProperty.RegisterAttached(
            "Updating",
            typeof(bool),
            typeof(PasswordBoxBinding));

        public static string GetPassword(PasswordBox element)
        {
            return (string)element.GetValue(PasswordProperty);
        }

        public static void SetPassword(PasswordBox element, string value)
        {
            element.SetValue(PasswordProperty, value);
        }

        private static void OnPasswordChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var passwordBox = (PasswordBox)sender;
            passwordBox.PasswordChanged -= OnPasswordBoxPasswordChanged;
            if (!(bool)passwordBox.GetValue(UpdatingProperty))
            {
                passwordBox.Password = args.NewValue as string ?? string.Empty;
            }

            passwordBox.PasswordChanged += OnPasswordBoxPasswordChanged;
        }

        private static void OnPasswordBoxPasswordChanged(object sender, RoutedEventArgs args)
        {
            var passwordBox = (PasswordBox)sender;
            passwordBox.SetValue(UpdatingProperty, true);
            SetPassword(passwordBox, passwordBox.Password);
            passwordBox.SetValue(UpdatingProperty, false);
        }
    }
}
