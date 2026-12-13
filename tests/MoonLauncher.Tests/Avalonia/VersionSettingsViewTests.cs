using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Avalonia.Converters;
using MoonLauncher.Avalonia.Views;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Settings;
using MoonLauncher.Tests.Game;
using MoonLauncher.ViewModels.Game;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.Avalonia
{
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
                    Assert.Equal(4, combos.Count);
                    Assert.Equal("all", combos[0].SelectedValue);
                    Assert.Equal("custom", combos[1].SelectedValue);
                    Assert.Equal("manual", combos[2].SelectedValue);
                    Assert.Equal("windowed", combos[3].SelectedValue);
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

        private static void EnsureResources()
        {
            Application app = Application.Current;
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
