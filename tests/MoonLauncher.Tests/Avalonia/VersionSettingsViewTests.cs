using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Avalonia.Converters;
using MoonLauncher.Avalonia.Views;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Settings;
using MoonLauncher.Tests.Content;
using MoonLauncher.Tests.Game;
using MoonLauncher.ViewModels.Game;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.Avalonia
{
    [Collection("AvaloniaHeadless")]
    public sealed class VersionSettingsViewTests
    {
        [AvaloniaFact]
        public void ViewBindsExistingOverridesWithoutOverwritingThem()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-vs-view-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                EnsureResources();
                var repo = new GameRepo(Path.Combine(dir, "game"));
                string versionDir = repo.VersionDir("1.20");
                Directory.CreateDirectory(versionDir);
                File.WriteAllText(repo.VersionJsonPath("1.20"), "{}");
                using (var store = new InstanceSettingsStore(repo, "1.20"))
                {
                    store.Isolation = "all";
                    store.JavaPath = "C:\\java\\javaw.exe";
                    store.MemoryAuto = false;
                    store.MemoryMb = 6144;
                    store.WindowMode = "windowed";
                    store.WindowWidth = 1600;
                    store.WindowHeight = 900;
                    store.SaveNow();
                }

                using (var settings = new CoreSettings(Path.Combine(dir, "settings.json")))
                {
                    var accountStore = new AccountStore(settings, new PlainCipher(), Path.Combine(dir, "accounts.json"));
                    var accounts = new AccountService(accountStore);
                    var http = new FakeHttpClient();
                    var home = new HomeViewModel(
                        new InlineDispatcher(), repo, accounts, new MicrosoftAuth(http),
                        new LaunchService(repo.GameDir), new JavaManager(http, new Downloader(http, settings), Path.Combine(dir, "java"), settings, null),
                        new CrashAnalyzer(), settings, new FakeDialogs(), new FakePicker());
                    var vm = new VersionSettingsViewModel(
                        new InlineDispatcher(), repo, settings, home, null, new FakeDialogs(), new FakePicker());

                    var view = new VersionSettingsView { DataContext = vm };
                    var window = new Window { Content = view, Width = 1100, Height = 700 };
                    window.Show();

                    var combos = view.GetVisualDescendants().OfType<ComboBox>().ToList();
                    Assert.Equal(8, combos.Count);
                    Assert.Equal("all", combos[0].SelectedValue);
                    Assert.Equal("custom", combos[1].SelectedValue);
                    Assert.Equal("manual", combos[2].SelectedValue);
                    Assert.Equal("windowed", combos[3].SelectedValue);
                    Assert.Equal(string.Empty, combos.Single(c => ReferenceEquals(c.ItemsSource, vm.GcOptions)).SelectedValue);
                    Assert.Equal("all", vm.Isolation);
                    Assert.Equal("C:\\java\\javaw.exe", vm.JavaPath);
                    Assert.Equal("6144", vm.MemoryMbText);
                    Assert.Equal("1600", vm.WindowWidthText);
                    Assert.Equal("900", vm.WindowHeightText);

                    window.Close();
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [AvaloniaFact]
        public async Task ContentSectionsBindListsAndRendererToggle()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-vs-content-view-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                EnsureResources();
                var repo = new GameRepo(Path.Combine(dir, "game"));
                string versionDir = repo.VersionDir("1.20");
                Directory.CreateDirectory(Path.Combine(versionDir, "mods"));
                Directory.CreateDirectory(Path.Combine(versionDir, "resourcepacks"));
                Directory.CreateDirectory(Path.Combine(versionDir, "shaderpacks", "folder-shader"));
                File.WriteAllText(repo.VersionJsonPath("1.20"),
                    "{\"id\":\"1.20\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]}");
                string sodiumJar = Path.Combine(versionDir, "mods", "sodium.jar");
                ContentTestFiles.WriteJar(sodiumJar, "fabric.mod.json", "{\"id\":\"sodium\"}");
                ContentTestFiles.WriteZip(Path.Combine(versionDir, "resourcepacks", "pack.zip"));

                using (var settings = new CoreSettings(Path.Combine(dir, "settings.json")))
                {
                    var accountStore = new AccountStore(settings, new PlainCipher(), Path.Combine(dir, "accounts.json"));
                    var accounts = new AccountService(accountStore);
                    var http = new FakeHttpClient();
                    var home = new HomeViewModel(
                        new InlineDispatcher(), repo, accounts, new MicrosoftAuth(http),
                        new LaunchService(repo.GameDir), new JavaManager(http, new Downloader(http, settings), Path.Combine(dir, "java"), settings, null),
                        new CrashAnalyzer(), settings, new FakeDialogs(), new FakePicker());
                    using (var store = new InstanceSettingsStore(repo, "1.20"))
                    {
                        store.Isolation = "all";
                        store.SaveNow();
                    }

                    var vm = new VersionSettingsViewModel(
                        new InlineDispatcher(), repo, settings, home, null, new FakeDialogs(), new FakePicker());
                    var view = new VersionSettingsView { DataContext = vm };
                    var window = new Window { Content = view, Width = 1100, Height = 700 };
                    window.Show();
                    vm.OnNavigatedTo();
                    await WaitForIdle(vm);

                    vm.SelectSection("mods");
                    window.UpdateLayout();
                    var modItem = Assert.Single(vm.LocalContent.Mods);
                    var modToggle = view.GetVisualDescendants().OfType<ToggleButton>()
                        .Single(t => ReferenceEquals(t.DataContext, modItem));
                    Assert.Equal(true, modToggle.IsChecked);
                    modToggle.Command.Execute(modToggle.CommandParameter);
                    await WaitFor(() => !vm.LocalContent.ToggleModCommand.IsRunning
                        && !vm.LocalContent.IsLoadingMods
                        && !vm.LocalContent.IsLoadingRenderers);
                    Assert.False(vm.LocalContent.Mods.Single().Enabled);
                    Assert.True(File.Exists(sodiumJar + ".disabled"));

                    vm.SelectSection("resourcepacks");
                    window.UpdateLayout();
                    var filter = view.GetVisualDescendants().OfType<ComboBox>()
                        .Single(c => ReferenceEquals(c.ItemsSource, vm.LocalContent.PackFilterOptions));
                    Assert.Equal("all", filter.SelectedValue);
                    var packList = view.GetVisualDescendants().OfType<ItemsControl>()
                        .Single(i => ReferenceEquals(i.ItemsSource, vm.LocalContent.Packs));
                    Assert.Equal(2, packList.GetVisualDescendants().OfType<ToggleButton>().Count());
                    vm.LocalContent.PackFilter = "shaderpacks";
                    Assert.Single(vm.LocalContent.Packs);
                    Assert.True(vm.LocalContent.Packs[0].IsDirectory);

                    vm.SelectSection("advanced");
                    window.UpdateLayout();
                    var sodium = vm.LocalContent.Renderers.Single(r => r.Kind == MoonLauncher.Core.Content.RendererKind.Sodium);
                    Assert.False(sodium.IsEnabled);
                    var toggleButton = view.GetVisualDescendants().OfType<Button>()
                        .Single(b => ReferenceEquals(b.CommandParameter, sodium));
                    toggleButton.Command.Execute(toggleButton.CommandParameter);
                    await WaitFor(() => !vm.LocalContent.ToggleRendererCommand.IsRunning
                        && !vm.LocalContent.IsLoadingMods
                        && !vm.LocalContent.IsLoadingRenderers);
                    Assert.True(File.Exists(sodiumJar));
                    Assert.True(sodium.IsEnabled);
                    Assert.True(vm.LocalContent.Mods.Single().Enabled);

                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [AvaloniaFact]
        public async Task ChangingIsolationComboBoxUpdatesLaunchGameDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-vs-isolation-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                EnsureResources();
                var repo = new GameRepo(Path.Combine(dir, "game"));
                Directory.CreateDirectory(repo.VersionDir("1.20"));
                File.WriteAllText(repo.VersionJsonPath("1.20"),
                    "{\"id\":\"1.20\",\"type\":\"release\",\"mainClass\":\"net.minecraft.client.main.Main\",\"minecraftArguments\":\"--gameDir ${game_directory}\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]}");
                using (var store = new InstanceSettingsStore(repo, "1.20"))
                {
                    store.Isolation = "all";
                    store.SaveNow();
                }

                using (var settings = new CoreSettings(Path.Combine(dir, "settings.json")))
                {
                    settings.Set("launch.isolation", "all");
                    var accountStore = new AccountStore(settings, new PlainCipher(), Path.Combine(dir, "accounts.json"));
                    var accounts = new AccountService(accountStore);
                    var http = new FakeHttpClient();
                    var launch = new LaunchService(repo.GameDir, settings);
                    var home = new HomeViewModel(
                        new InlineDispatcher(), repo, accounts, new MicrosoftAuth(http),
                        launch, new JavaManager(http, new Downloader(http, settings), Path.Combine(dir, "java"), settings, null),
                        new CrashAnalyzer(), settings, new FakeDialogs(), new FakePicker());
                    var vm = new VersionSettingsViewModel(
                        new InlineDispatcher(), repo, settings, home, null, new FakeDialogs(), new FakePicker());
                    var view = new VersionSettingsView { DataContext = vm };
                    var window = new Window { Content = view, Width = 1100, Height = 700 };
                    window.Show();
                    vm.OnNavigatedTo();
                    await WaitForIdle(vm);

                    vm.SelectSection("launch");
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var combo = view.GetVisualDescendants().OfType<ComboBox>()
                        .Single(c => ReferenceEquals(c.ItemsSource, vm.IsolationOptions));
                    combo.SelectedValue = "none";
                    Dispatcher.UIThread.RunJobs();
                    await Task.Delay(50);
                    Dispatcher.UIThread.RunJobs();
                    vm.OnNavigatedFrom();

                    Assert.Equal("none", MoonLauncher.Core.Content.ContentDirResolver.ResolveIsolation(repo, settings, "1.20"));
                    VersionInfo loaded = VersionInfo.Load(repo.VersionsDir, "1.20");
                    var args = launch.BuildArguments(loaded, new OfflineGameSession("Test"), new LaunchOptions());
                    int idx = args.IndexOf("--gameDir");
                    Assert.Equal(repo.GameDir, args[idx + 1]);
                    Assert.Equal(repo.GameDir, launch.BuildStartInfo(loaded, new OfflineGameSession("Test"), "java", new LaunchOptions()).WorkingDirectory);

                    vm.OnNavigatedTo();
                    await WaitForIdle(vm);
                    combo = view.GetVisualDescendants().OfType<ComboBox>()
                        .Single(c => ReferenceEquals(c.ItemsSource, vm.IsolationOptions));
                    combo.SelectedValue = "all";
                    Dispatcher.UIThread.RunJobs();
                    await Task.Delay(50);
                    Dispatcher.UIThread.RunJobs();
                    vm.OnNavigatedFrom();

                    Assert.Equal("all", MoonLauncher.Core.Content.ContentDirResolver.ResolveIsolation(repo, settings, "1.20"));
                    Assert.Equal(repo.VersionDir("1.20"), launch.ResolveGameDirectory(loaded));
                    Assert.Equal(repo.VersionDir("1.20"), launch.BuildStartInfo(loaded, new OfflineGameSession("Test"), "java", new LaunchOptions()).WorkingDirectory);
                    window.Close();
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [AvaloniaFact]
        public async Task WorldsServersGcAndQuickPlayBindInView()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-vs-advanced-view-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                EnsureResources();
                var repo = new GameRepo(Path.Combine(dir, "game"));
                string versionDir = repo.VersionDir("1.20.1");
                Directory.CreateDirectory(versionDir);
                File.WriteAllText(repo.VersionJsonPath("1.20.1"), "{\"id\":\"1.20.1\",\"type\":\"release\"}");

                string worldDir = Path.Combine(versionDir, "saves", "Survival");
                Directory.CreateDirectory(worldDir);
                var data = MoonLauncher.Core.Nbt.NbtValue.CreateCompound();
                data["LevelName"] = MoonLauncher.Core.Nbt.NbtValue.CreateString("生存世界");
                data["Version"] = MoonLauncher.Core.Nbt.NbtValue.CreateCompound();
                data["Version"]["Name"] = MoonLauncher.Core.Nbt.NbtValue.CreateString("1.20.1");
                var root = MoonLauncher.Core.Nbt.NbtValue.CreateCompound();
                root["Data"] = data;
                File.WriteAllBytes(Path.Combine(worldDir, "level.dat"), MoonLauncher.Core.Nbt.NbtCodec.WriteGzip(root));

                var serverDoc = MoonLauncher.Core.Servers.ServerListDocument.CreateEmpty();
                serverDoc.Add(MoonLauncher.Core.Servers.ServerEntry.Create("Hypixel", "mc.hypixel.net"));
                new MoonLauncher.Core.Servers.ServerListService().Save(Path.Combine(versionDir, "servers.dat"), serverDoc);

                using (var settings = new CoreSettings(Path.Combine(dir, "settings.json")))
                using (var store = new InstanceSettingsStore(repo, "1.20.1"))
                {
                    store.Isolation = "all";
                    store.Gc = "zgc";
                    store.QuickPlayMode = "multiplayer";
                    store.QuickPlayTarget = "mc.example.com:25565";
                    store.SaveNow();

                    var accountStore = new AccountStore(settings, new PlainCipher(), Path.Combine(dir, "accounts.json"));
                    var http = new FakeHttpClient();
                    var home = new HomeViewModel(
                        new InlineDispatcher(), repo, new AccountService(accountStore), new MicrosoftAuth(http),
                        new LaunchService(repo.GameDir), new JavaManager(http, new Downloader(http, settings), Path.Combine(dir, "java"), settings, null),
                        new CrashAnalyzer(), settings, new FakeDialogs(), new FakePicker());
                    var vm = new VersionSettingsViewModel(
                        new InlineDispatcher(), repo, settings, home, null, new FakeDialogs(), new FakePicker());
                    var view = new VersionSettingsView { DataContext = vm };
                    var window = new Window { Content = view, Width = 1100, Height = 700 };
                    window.Show();
                    vm.OnNavigatedTo();
                    await WaitForIdle(vm);

                    vm.SelectSection("worlds");
                    window.UpdateLayout();
                    var worldList = view.GetVisualDescendants().OfType<ItemsControl>()
                        .Single(i => !(i is ComboBox) && ReferenceEquals(i.ItemsSource, vm.Worlds.Worlds));
                    Assert.Single(vm.Worlds.Worlds);
                    Assert.Contains(worldList.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "生存世界");
                    Assert.Contains(worldList.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "1.20.1");

                    vm.SelectSection("servers");
                    window.UpdateLayout();
                    var serverList = view.GetVisualDescendants().OfType<ItemsControl>()
                        .Single(i => !(i is ComboBox) && ReferenceEquals(i.ItemsSource, vm.Servers.Servers));
                    var nameBox = serverList.GetVisualDescendants().OfType<TextBox>().First(t => t.Text == "Hypixel");
                    nameBox.Text = "Hypixel Updated";
                    Assert.Equal("Hypixel Updated", vm.Servers.Servers[0].Name);
                    vm.Servers.SaveCommand.Execute(null);
                    await WaitFor(() => !vm.Servers.IsSaving);
                    Assert.False(vm.Servers.HasError);

                    vm.SelectSection("advanced");
                    window.UpdateLayout();
                    var combos = view.GetVisualDescendants().OfType<ComboBox>().ToList();
                    var gcCombo = combos.Single(c => ReferenceEquals(c.ItemsSource, vm.GcOptions));
                    Assert.Equal("zgc", gcCombo.SelectedValue);
                    Assert.Equal("ZGC", vm.GcOptions[gcCombo.SelectedIndex].Label);
                    Assert.Contains("Java 15", vm.GcHint);
                    Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == vm.GcHint);

                    gcCombo.SelectedValue = "shenandoahgc";
                    Assert.Equal("shenandoahgc", vm.GcMode);
                    Assert.Contains("Java 12", vm.GcHint);
                    vm.OnNavigatedFrom();
                    using (var reloaded = new InstanceSettingsStore(repo, "1.20.1"))
                    {
                        Assert.Equal("shenandoahgc", reloaded.Gc);
                    }

                    var modeCombo = combos.Single(c => ReferenceEquals(c.ItemsSource, vm.QuickPlayModeOptions));
                    Assert.Equal("multiplayer", modeCombo.SelectedValue);
                    var texts = view.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text ?? "<null>").ToArray();
                    Assert.True(texts.Contains("mc.example.com:25565"), string.Join(" | ", texts));

                    modeCombo.SelectedValue = "singleplayer";
                    Assert.True(vm.IsQuickPlaySingleplayer);
                    var worldCombo = combos.Single(c => ReferenceEquals(c.ItemsSource, vm.Worlds.Worlds));
                    worldCombo.SelectedValue = "Survival";
                    Assert.Equal("Survival", vm.QuickPlayTarget);

                    window.Close();
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static async Task WaitForIdle(VersionSettingsViewModel vm)
        {
            for (int i = 0; i < 200 && (vm.LocalContent.IsLoadingMods || vm.LocalContent.IsLoadingPacks
                || vm.LocalContent.IsLoadingRenderers || vm.Worlds.IsLoading || vm.Servers.IsLoading); i++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10);
            }
        }

        private static async Task WaitFor(Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); i++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10);
            }

            Assert.True(condition(), "Timed out waiting for condition");
        }

        private static void EnsureResources()
        {
            Application app = Application.Current;
            if (app.Styles.Count == 0) app.Styles.Add(new global::Avalonia.Themes.Fluent.FluentTheme());
            if (!app.Resources.ContainsKey("BoolNotConverter")) app.Resources["BoolNotConverter"] = new BoolNotConverter();
            if (!app.Resources.ContainsKey("IconKeyConverter")) app.Resources["IconKeyConverter"] = new IconKeyConverter();
            if (!app.Resources.ContainsKey("VersionIconAssetConverter")) app.Resources["VersionIconAssetConverter"] = new VersionIconAssetConverter();
            if (!app.Resources.ContainsKey("BytesToBitmapConverter")) app.Resources["BytesToBitmapConverter"] = new BytesToBitmapConverter();
            if (!app.Resources.ContainsKey("BoolToOpacityConverter")) app.Resources["BoolToOpacityConverter"] = new BoolToOpacityConverter();
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText) { protectedText = plainText; return true; }
            public bool TryUnprotect(string protectedText, out string plainText) { plainText = protectedText; return true; }
        }

        private sealed class FakeDialogs : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }
            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(true); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class FakePicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult<string>(null); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult<string>(null); }
        }
    }
}
