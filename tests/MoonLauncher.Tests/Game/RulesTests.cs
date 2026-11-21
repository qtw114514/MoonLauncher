using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class RulesTests
    {
        [Fact]
        public void MissingRulesAllowEverything()
        {
            Assert.True(LaunchRules.Allows(null));
            Assert.True(LaunchRules.Allows(JNode.CreateArray()));
        }

        [Fact]
        public void CurrentOsRuleControlsAllowAndDisallow()
        {
            JNode allow = JNode.Parse(
                "[{\"action\":\"allow\",\"os\":{\"name\":\"" + LaunchRules.CurrentOsName + "\"}}]");
            JNode disallow = JNode.Parse(
                "[{\"action\":\"disallow\",\"os\":{\"name\":\"" + LaunchRules.CurrentOsName + "\"}}]");

            Assert.True(LaunchRules.Allows(allow));
            Assert.False(LaunchRules.Allows(disallow));
        }

        [Fact]
        public void OtherOsRuleDoesNotMatch()
        {
            string other = PlatformInfo.IsWindows ? "linux" : "windows";
            JNode rules = JNode.Parse("[{\"action\":\"allow\",\"os\":{\"name\":\"" + other + "\"}}]");

            Assert.False(LaunchRules.Allows(rules));
        }

        [Fact]
        public void LastMatchingRuleWins()
        {
            JNode allowThenDisallow = JNode.Parse(
                "[{\"action\":\"allow\"},{\"action\":\"disallow\"}]");
            JNode disallowThenAllow = JNode.Parse(
                "[{\"action\":\"disallow\"},{\"action\":\"allow\"}]");

            Assert.False(LaunchRules.Allows(allowThenDisallow));
            Assert.True(LaunchRules.Allows(disallowThenAllow));
        }

        [Fact]
        public void FeatureRulesRequireDisabledFeaturesDuringInstall()
        {
            JNode wantsOn = JNode.Parse(
                "[{\"action\":\"allow\",\"features\":{\"is_demo_version\":true}}]");
            JNode wantsOff = JNode.Parse(
                "[{\"action\":\"allow\",\"features\":{\"is_demo_version\":false}}]");

            Assert.False(LaunchRules.Allows(wantsOn));
            Assert.True(LaunchRules.Allows(wantsOff));
        }

        [Fact]
        public void NativeClassifierMatchesOnlyCurrentPlatform()
        {
            string forCurrent = PlatformInfo.IsWindows
                ? "natives-windows"
                : PlatformInfo.IsMac ? "natives-macos" : "natives-linux";
            string forOther = PlatformInfo.IsWindows
                ? "natives-linux"
                : "natives-windows";

            Assert.True(LaunchRules.IsNativeClassifierForCurrentPlatform(forCurrent));
            Assert.False(LaunchRules.IsNativeClassifierForCurrentPlatform(forOther));
            Assert.False(LaunchRules.IsNativeClassifierForCurrentPlatform(null));
            Assert.False(LaunchRules.IsNativeClassifierForCurrentPlatform("sources"));
        }
    }
}
