using System;
using System.Windows.Markup;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Markup
{
    // 四边等值间距；来源同 ThemeCornerRadiusExtension
    [MarkupExtensionReturnType(typeof(System.Windows.Thickness))]
    public sealed class ThemeThicknessExtension : MarkupExtension
    {
        public string Token { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var field = typeof(ThemeTokens).GetField(Token);
            if (field == null)
            {
                throw new InvalidOperationException("unknown theme token: " + Token);
            }

            double value = (double)field.GetValue(null);
            return new System.Windows.Thickness(value, value, value, value);
        }
    }
}
