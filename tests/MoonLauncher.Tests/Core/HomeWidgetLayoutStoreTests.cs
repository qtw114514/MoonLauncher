using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Plugins;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.Core
{
    public sealed class HomeWidgetLayoutStoreTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-home-layout-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void SavesLoadsSanitizesAndResetsLayoutPreferences()
        {
            Directory.CreateDirectory(_directory);
            string settingsPath = Path.Combine(_directory, "settings.json");

            using (var settings = new CoreSettings(settingsPath))
            {
                var store = new HomeWidgetLayoutStore(settings);
                HomeWidgetLayoutSnapshot initial = store.Load();
                Assert.Empty(initial.Order);
                Assert.Empty(initial.Sizes);

                store.Save(new HomeWidgetLayoutSnapshot(
                    new[] { "p1/w1", "p2/w2", "p1/w1", "" },
                    new Dictionary<string, string>
                    {
                        { "p1/w1", "lg" },
                        { "p2/w2", "invalid" },
                        { "p3/w3", "sm" },
                    }));
                settings.SaveNow();
            }

            using (var reloadedSettings = new CoreSettings(settingsPath))
            {
                var store = new HomeWidgetLayoutStore(reloadedSettings);
                HomeWidgetLayoutSnapshot loaded = store.Load();
                Assert.Equal(new[] { "p1/w1", "p2/w2" }, loaded.Order);
                Assert.Equal(2, loaded.Sizes.Count);
                Assert.Equal("lg", loaded.Sizes["p1/w1"]);
                Assert.Equal("sm", loaded.Sizes["p3/w3"]);
                Assert.False(loaded.Sizes.ContainsKey("p2/w2"));

                store.Reset();
                Assert.Null(reloadedSettings.GetNode(HomeWidgetLayoutStore.SettingKey));
                HomeWidgetLayoutSnapshot afterReset = store.Load();
                Assert.Empty(afterReset.Order);
                Assert.Empty(afterReset.Sizes);
            }
        }

        [Fact]
        public void LoadIgnoresMalformedSettingsNode()
        {
            Directory.CreateDirectory(_directory);
            string settingsPath = Path.Combine(_directory, "settings.json");
            using (var settings = new CoreSettings(settingsPath))
            {
                settings.SetNode(HomeWidgetLayoutStore.SettingKey, JNode.CreateString("corrupt"));
                var store = new HomeWidgetLayoutStore(settings);
                HomeWidgetLayoutSnapshot snapshot = store.Load();
                Assert.Empty(snapshot.Order);
                Assert.Empty(snapshot.Sizes);
            }
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, true);
                }
            }
            catch
            {
            }
        }
    }
}
