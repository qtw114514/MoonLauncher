using System;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Platform
{
    public class PlatformInfoTests
    {
        [Fact]
        public void ExactlyOneOperatingSystemFlagIsSet()
        {
            int count = (PlatformInfo.IsWindows ? 1 : 0)
                + (PlatformInfo.IsMac ? 1 : 0)
                + (PlatformInfo.IsLinux ? 1 : 0);

            Assert.Equal(1, count);
        }

        [Fact]
        public void ArchReturnsKnownValue()
        {
            Assert.Contains(PlatformInfo.Arch, new[] { "x64", "arm64", "x86" });
        }

        [Fact]
        public void Is64BitMatchesEnvironment()
        {
            Assert.Equal(Environment.Is64BitOperatingSystem, PlatformInfo.Is64Bit);
        }

        [Fact]
        public void PathComparisonMatchesPlatformConvention()
        {
            var expected = PlatformInfo.IsWindows
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            Assert.Equal(expected, PlatformInfo.PathComparison);
        }
    }
}
