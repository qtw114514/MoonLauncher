using System;
using System.Windows.Markup;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Markup
{
    // net48 的 Setter.Value 与元素内联属性都不对 x:Static double 做 CornerRadius 转换；经扩展走 CLR 构造
    [MarkupExtensionReturnType(typeof(System.Windows.CornerRadius))]
    public sealed class ThemeCornerRadiusExtension : MarkupExtension
    {
        public string Token { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var field = typeof(ThemeTokens).GetField(Token);
            if (field == null)
            {
                throw new InvalidOperationException("unknown theme token: " + Token);
            }

            return new System.Windows.CornerRadius((double)field.GetValue(null));
        }
    }
}
