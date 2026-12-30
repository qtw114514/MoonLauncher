using System.Reflection;
using MoonLauncher.Avalonia.Services.Motion;
using MoonLauncher.ViewModels.Ui;
using Xunit;

namespace MoonLauncher.Tests.Avalonia
{
    public sealed class SmoothWheelScrollTests
    {
        [Fact]
        public void WheelDownProducesPositiveOffsetDeltaAndWheelUpProducesNegative()
        {
            var method = typeof(SmoothWheelScroll).GetMethod("ComputeDeltaPixels", BindingFlags.Static | BindingFlags.NonPublic);

            Assert.NotNull(method);
            double downPixels = (double)method.Invoke(null, new object[] { -1.0 });
            double upPixels = (double)method.Invoke(null, new object[] { 1.0 });

            Assert.Equal(ThemeTokens.WheelLinePixels, downPixels);
            Assert.Equal(-ThemeTokens.WheelLinePixels, upPixels);
        }
    }
}
