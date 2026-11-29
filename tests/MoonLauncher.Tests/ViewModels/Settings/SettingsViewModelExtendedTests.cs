using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Updates;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.ViewModels.Settings
{
    public class SettingsViewModelExtendedTests : IDisposable
    {
        private readonly string _directory;

        public SettingsViewModelExtendedTests()
        {
            _directory = Path.Combine(Path.GetTempPath(), "ml-settings-vm-extended-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            ThemeTokens.TrySetAccent("#93A7FF");
        }

        public void Dispose()
        {
            ThemeTokens.TrySetAccent("#93A7FF");
            try
            {
                Directory.Delete(_directory, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void DefaultsMatchSettingsPage()
        {
            SettingsViewModel viewModel = CreateViewModel(new CoreSettings(NewSettingsPath()));

            Assert.Equal(1280, viewModel.WindowWidth);
            Assert.Equal(720, viewModel.WindowHeight);
            Assert.True(viewModel.AutoMemory);
            Assert.Equal("mirrorFirst", viewModel.GameSource);
            Assert.Equal("mirrorFirst", viewModel.ModSource);
            Assert.True(viewModel.AutoCheckUpdates);
            Assert.True(viewModel.BmclapiEnabled);
            Assert.True(viewModel.McimEnabled);
        }

        [Fact]
        public void SectionSelectionSwitchesCommonAndAdvancedModes()
        {
            SettingsViewModel viewModel = CreateViewModel(new CoreSettings(NewSettingsPath()));

            viewModel.SelectSection("sec-java");

            Assert.Equal(SettingsViewModel.AdvancedMode, viewModel.SelectedMode);
            Assert.Equal("sec-java", viewModel.SelectedSection);
            Assert.True(viewModel.IsAdvancedMode);

            viewModel.SelectSection("download");

            Assert.Equal(SettingsViewModel.CommonMode, viewModel.SelectedMode);
            Assert.Equal("sec-download", viewModel.SelectedSection);
            Assert.True(viewModel.IsCommonMode);

            viewModel.SelectSection("not-a-section");
            Assert.Equal("sec-download", viewModel.SelectedSection);
        }

        [Fact]
        public void ExtendedSettersImmediatelyPersistToExpectedKeys()
        {
            var settings = new CoreSettings(NewSettingsPath());
            SettingsViewModel viewModel = CreateViewModel(settings);

            viewModel.AfterLaunch = "hide";
            viewModel.AutoMemory = false;
            viewModel.WindowTitle = "Minecraft {version}";
            viewModel.GameSource = "officialOnly";
            viewModel.ModSource = "officialFirst";
            viewModel.DownloadThreads = 24;
            viewModel.SpeedLimitKbps = 512;
            viewModel.BackgroundImagePath = "background.png";
            viewModel.HomeUrl = "https://example.test/home";
            viewModel.AutoCheckUpdates = false;
            viewModel.JvmArguments = "-XX:+UseZGC";
            viewModel.GameArguments = "--demo";
            viewModel.BmclapiEnabled = false;
            viewModel.McimEnabled = false;
            viewModel.UpdateSources = "https://example.test/feed.json";

            Assert.Equal("hide", settings.GetString("launch.afterLaunch", string.Empty));
            Assert.False(settings.GetBool("launch.memoryAuto", true));
            Assert.Equal("Minecraft {version}", settings.GetString("launch.windowTitle", string.Empty));
            Assert.Equal("officialOnly", settings.GetString("download.gameSource", string.Empty));
            Assert.Equal("officialFirst", settings.GetString("download.modSource", string.Empty));
            Assert.Equal(24, settings.GetInt("download.threads", 0));
            Assert.Equal(512, settings.GetInt("download.speedLimitKbps", 0));
            Assert.Equal("background.png", settings.GetString("ui.backgroundImage", string.Empty));
            Assert.Equal("https://example.test/home", settings.GetString("ui.homeUrl", string.Empty));
            Assert.False(settings.GetBool("updates.autoCheck", true));
            Assert.Equal("-XX:+UseZGC", settings.GetString("launch.jvmArgs", string.Empty));
            Assert.Equal("--demo", settings.GetString("launch.gameArgs", string.Empty));
            Assert.False(settings.GetBool("mirrors.bmclapi", true));
            Assert.False(settings.GetBool("mirrors.mcim", true));
            Assert.Equal("https://example.test/feed.json", settings.GetString("updates.sources", string.Empty));
        }

        [Fact]
        public void AccentUsesThemeTokensAndRejectsInvalidValues()
        {
            var settings = new CoreSettings(NewSettingsPath());
            SettingsViewModel viewModel = CreateViewModel(settings);

            viewModel.Accent = "#63b850";

            Assert.Equal("#63B850", viewModel.Accent);
            Assert.Equal("#FF63B850", ThemeTokens.ColorAccent);
            Assert.Equal("#63B850", settings.GetString("ui.accent", string.Empty));

            viewModel.Accent = "not-a-color";
            Assert.Equal("#63B850", viewModel.Accent);
        }

        [Fact]
        public async Task FileJavaAndUpdateCommandsUseInjectedFacades()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var picker = new FakeFilePicker { NextPath = "image.png" };
            var java = new FakeJavaFacade();
            var updates = new FakeUpdateFacade();
            SettingsViewModel viewModel = CreateViewModel(settings, picker, updates, java);

            await viewModel.PickBackgroundAsync();
            Assert.Equal("image.png", viewModel.BackgroundImagePath);

            await viewModel.ScanJavaAsync();
            Assert.Equal(1, java.ScanCount);
            Assert.Equal(2, viewModel.JavaRuntimes.Count);

            picker.NextPath = "java.exe";
            await viewModel.AddJavaAsync();
            Assert.Equal("java.exe", viewModel.JavaPath);

            await viewModel.DownloadJavaAsync();
            Assert.Equal(1, java.DownloadCount);
            Assert.Equal("downloaded-java.exe", viewModel.JavaPath);

            await viewModel.CheckUpdateAsync();
            Assert.Equal(1, updates.CheckCount);
            Assert.NotNull(viewModel.UpdateResult);
        }

        [Fact]
        public async Task ApplyUpdateDownloadsAndReportsReady()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var updates = new FakeUpdateFacade
            {
                ApplyResult = true,
                Result = new UpdateCheckResult
                {
                    CurrentVersion = SemanticVersion.Parse("0.1.0"),
                    Artifact = new UpdateArtifact { Version = "0.2.0" },
                },
            };
            SettingsViewModel viewModel = CreateViewModel(settings, updates: updates);

            await viewModel.CheckUpdateAsync();
            Assert.True(viewModel.ApplyUpdateCommand.CanExecute(null));

            await viewModel.ApplyUpdateAsync();

            Assert.Equal(1, updates.ApplyCount);
            Assert.Equal(MoonLauncher.Core.Localization.L.SettingsUi.UpdateReady, viewModel.UpdateStatusText);
        }

        [Fact]
        public async Task ApplyUpdateWithoutResultDoesNothing()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var updates = new FakeUpdateFacade();
            SettingsViewModel viewModel = CreateViewModel(settings, updates: updates);

            await viewModel.ApplyUpdateAsync();

            Assert.Equal(0, updates.ApplyCount);
        }

        private SettingsViewModel CreateViewModel(
            CoreSettings settings,
            IFilePickerService picker = null,
            IUpdateFacade updates = null,
            IJavaSettingsFacade java = null)
        {
            return new SettingsViewModel(new InlineDispatcher(), settings, new FakeShellService(), picker, updates, java);
        }

        private string NewSettingsPath()
        {
            return Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json");
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class FakeShellService : IShellService
        {
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }

        private sealed class FakeFilePicker : IFilePickerService
        {
            public string NextPath { get; set; }
            public Task<string> PickFileAsync(string filters) { return Task.FromResult(NextPath); }
            public Task<string> PickFolderAsync() { return Task.FromResult(NextPath); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult(NextPath); }
        }

        private sealed class FakeJavaFacade : IJavaSettingsFacade
        {
            public int ScanCount { get; private set; }
            public int DownloadCount { get; private set; }

            public Task<IList<JavaRuntimeOption>> ScanJavaAsync()
            {
                ScanCount++;
                IList<JavaRuntimeOption> result = new List<JavaRuntimeOption>
                {
                    new JavaRuntimeOption("Java 21", "scanned-java.exe"),
                };
                return Task.FromResult(result);
            }

            public Task<JavaRuntimeOption> DownloadJavaAsync()
            {
                DownloadCount++;
                return Task.FromResult(new JavaRuntimeOption("Java 21", "downloaded-java.exe"));
            }
        }

        private sealed class FakeUpdateFacade : IUpdateFacade
        {
            public int CheckCount { get; private set; }
            public int ApplyCount { get; private set; }
            public bool ApplyResult { get; set; }
            public UpdateCheckResult Result { get; set; }

            public Task<UpdateCheckResult> CheckForUpdateAsync()
            {
                CheckCount++;
                return Task.FromResult(Result ?? new UpdateCheckResult
                {
                    CurrentVersion = SemanticVersion.Parse("0.1.0"),
                });
            }

            public Task<bool> DownloadAndApplyAsync(UpdateCheckResult result, IProgress<double> progress, System.Threading.CancellationToken cancellationToken)
            {
                ApplyCount++;
                return Task.FromResult(ApplyResult);
            }
        }
    }
}
