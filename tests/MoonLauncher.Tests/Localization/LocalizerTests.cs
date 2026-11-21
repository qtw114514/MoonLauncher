using System.Collections.Generic;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using Xunit;

namespace MoonLauncher.Tests.Localization
{
    public class LocalizerTests
    {
        private readonly Localizer _localizer = new Localizer();

        [Fact]
        public void ReturnsEntryForCurrentCulture()
        {
            Assert.Equal("Ready", _localizer.Get("en-US", "app.status.ready"));
        }

        [Fact]
        public void FallsBackToBaseCulture()
        {
            // fr-FR 没有资源文件，整表回退 zh-CN
            Assert.Equal("就绪", _localizer.Get("fr-FR", "app.status.ready"));
        }

        [Fact]
        public void LogsWarningWhenFallingBackForMissingKey()
        {
            var localizer = new Localizer(new Dictionary<string, Dictionary<string, string>>
            {
                ["en-US"] = new Dictionary<string, string>(),
                [L.FallbackCulture] = new Dictionary<string, string>
                {
                    ["test.only.zh"] = "中文回退"
                }
            });

            string value = localizer.Get("en-US", "test.only.zh");

            Assert.Equal("中文回退", value);
            Assert.Contains("missing localization key: test.only.zh", JoinRecent());
        }

        [Fact]
        public void FallsBackWhenKeyMissingEverywhere()
        {
            string value = _localizer.Get("en-US", "app.no.such.key");

            Assert.Equal(string.Empty, value);
            Assert.Contains("missing localization key: app.no.such.key", JoinRecent());
        }

        [Fact]
        public void UseCultureRaisesChangedAndSwitchesLookup()
        {
            bool raised = false;
            System.Action handler = () => raised = true;
            L.Changed += handler;
            try
            {
                L.UseCulture("en-US");

                Assert.True(raised);
                Assert.Equal("en-US", L.Culture);
                Assert.Equal("Ready", L.App.StatusReady);
            }
            finally
            {
                L.Changed -= handler;
                L.UseCulture(L.FallbackCulture);
            }
        }

        private static string JoinRecent()
        {
            return string.Join("\n", Log.RecentEntries());
        }
    }
}
