using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.Core.Updates;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using Xunit;
using JavaManager = MoonLauncher.Core.Game.JavaManager;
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
            ThemeTokens.TrySetAccent("#3B6CE3");
        }

        public void Dispose()
        {
            ThemeTokens.TrySetAccent("#3B6CE3");
            try
            {
                Directory.Delete(_directory, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void ThemeDefaultsToLightAndResetAppearanceRestoresLight()
        {
            string beforeTheme = ThemeTokens.CurrentTheme;
            try
            {
                ThemeTokens.SetTheme(ThemeTokens.ThemeLightValue);
                var settings = new CoreSettings(NewSettingsPath());
                SettingsViewModel viewModel = CreateViewModel(settings);

                Assert.True(viewModel.IsLightTheme);
                Assert.False(viewModel.IsDarkTheme);

                viewModel.SelectDarkThemeCommand.Execute(null);
                Assert.True(viewModel.IsDarkTheme);

                viewModel.ResetAppearanceCommand.Execute(null);
                Assert.True(viewModel.IsLightTheme);
                Assert.Equal(ThemeTokens.ThemeLightValue, ThemeTokens.CurrentTheme);
                Assert.Equal(ThemeTokens.ThemeLightValue, settings.GetString("ui.theme", string.Empty));
            }
            finally
            {
                ThemeTokens.SetTheme(beforeTheme);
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

            viewModel.SelectSection("sec-xbox");
            Assert.Equal("sec-xbox", viewModel.SelectedSection);
            Assert.True(viewModel.IsXboxSection);
            Assert.True(viewModel.IsCommonMode);

            viewModel.SelectSection("not-a-section");
            Assert.Equal("sec-xbox", viewModel.SelectedSection);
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
            Assert.Equal("#63B850", viewModel.CustomAccentInput);

            viewModel.Accent = "not-a-color";
            Assert.Equal("#63B850", viewModel.Accent);

            viewModel.CustomAccentInput = "#1E9";
            Assert.Equal("#1E9", viewModel.CustomAccentInput);
            Assert.Equal("#63B850", viewModel.Accent);

            viewModel.CustomAccentInput = "#228E4C";
            Assert.Equal("#228E4C", viewModel.Accent);
            Assert.Contains(viewModel.AccentOptions, o => o.Value == "#228E4C" && o.IsSelected);
        }

        [Fact]
        public void LanguageOptionsExposeReadableLabelsAndFullscreenDisablesWindowSize()
        {
            var settings = new CoreSettings(NewSettingsPath());
            SettingsViewModel viewModel = CreateViewModel(settings);

            Assert.Contains(viewModel.LanguageOptions, o => o.Value == "zh-CN" && o.Label == "简体中文");
            Assert.Contains(viewModel.LanguageOptions, o => o.Value == "en-US" && o.Label == "English");
            Assert.True(viewModel.IsWindowSizeEditable);

            viewModel.Fullscreen = true;
            Assert.False(viewModel.IsWindowSizeEditable);
        }

        [Fact]
        public async Task HasAvailableUpdateTracksUpdateResult()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var updates = new FakeUpdateFacade
            {
                Result = new UpdateCheckResult
                {
                    CurrentVersion = SemanticVersion.Parse("0.1.0"),
                    Artifact = new UpdateArtifact { Version = "0.2.0" },
                },
            };
            SettingsViewModel viewModel = CreateViewModel(settings, updates: updates);
            Assert.False(viewModel.HasAvailableUpdate);

            await viewModel.CheckUpdateAsync();
            Assert.True(viewModel.HasAvailableUpdate);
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

            string javaHome = Path.Combine(Path.GetTempPath(), "ml-addjava-" + Guid.NewGuid().ToString("N"));
            string javaBin = Path.Combine(javaHome, "bin");
            Directory.CreateDirectory(javaBin);
            string pickedExe = Path.Combine(javaBin, PlatformInfo.IsWindows ? "javaw.exe" : "java");
            File.WriteAllText(pickedExe, "exe");
            File.WriteAllText(Path.Combine(javaBin, PlatformInfo.IsWindows ? "java.exe" : "java"), "exe");
            picker.NextPath = javaHome;
            JavaManager.InstallProbeOverride = _ => Task.FromResult("21.0.1");
            try
            {
                await viewModel.AddJavaAsync();
            }
            finally
            {
                JavaManager.InstallProbeOverride = null;
            }

            Assert.Equal(pickedExe, viewModel.JavaPath);
            Directory.Delete(javaHome, true);

            Assert.Equal("zulu", viewModel.SelectedJavaDownloadSource.Value);
            viewModel.SelectedJavaDownloadSource = viewModel.JavaDownloadSources[1];
            viewModel.SelectedJavaDownloadVersion = viewModel.JavaDownloadVersions[1];
            await viewModel.DownloadJavaAsync();
            Assert.Equal(1, java.DownloadCount);
            Assert.Equal("mojang", java.LastVendor);
            Assert.Equal(17, java.LastMajor);
            Assert.Equal("downloaded-java.exe", viewModel.JavaPath);

            await viewModel.CheckUpdateAsync();
            Assert.Equal(1, updates.CheckCount);
            Assert.NotNull(viewModel.UpdateResult);
        }

        [Fact]
        public async Task AddJavaRejectsUnusableDirectoryWithoutOverwritingPath()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var picker = new FakeFilePicker { NextPath = _directory };
            SettingsViewModel viewModel = CreateViewModel(settings, picker);
            viewModel.JavaPath = "existing-java.exe";
            JavaManager.InstallProbeOverride = _ => Task.FromResult<string>(null);
            try
            {
                await viewModel.AddJavaAsync();
            }
            finally
            {
                JavaManager.InstallProbeOverride = null;
            }

            Assert.Equal("existing-java.exe", viewModel.JavaPath);
            Assert.Equal(L.SettingsUi.OperationFailed, viewModel.OperationStatusText);
        }

        [Fact]
        public void SelectedJavaRuntimeReflectsSavedCustomPath()
        {
            var settings = new CoreSettings(NewSettingsPath());
            settings.Set("launch.javaPath", "custom-jdk/bin/javaw.exe");

            SettingsViewModel viewModel = CreateViewModel(settings);

            Assert.Equal("custom-jdk/bin/javaw.exe", viewModel.SelectedJavaRuntime.Path);
            Assert.NotEqual(viewModel.JavaRuntimes[0], viewModel.SelectedJavaRuntime);
        }

        [Fact]
        public async Task UpdateCheckCanBeCancelled()
        {
            var updates = new FakeUpdateFacade
            {
                CheckGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),
            };
            SettingsViewModel viewModel = CreateViewModel(new CoreSettings(NewSettingsPath()), updates: updates);

            Task checking = viewModel.CheckUpdateAsync();
            Assert.True(viewModel.CancelUpdateCheckCommand.CanExecute(null));
            viewModel.CancelUpdateCheckCommand.Execute(null);
            await checking;

            Assert.True(updates.LastCancellationToken.IsCancellationRequested);
            Assert.False(viewModel.CancelUpdateCheckCommand.CanExecute(null));
            Assert.True(viewModel.CheckUpdateCommand.CanExecute(null));
            Assert.Equal(MoonLauncher.Core.Localization.L.Tasks.StatusCancelled, viewModel.UpdateStatusText);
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
        public async Task ApplyUpdateUsesSharedTaskAndPropagatesCancellation()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var tasks = new TaskService((CoreSettings)null);
            var updates = new FakeUpdateFacade
            {
                ApplyResult = true,
                ApplyGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),
                Result = new UpdateCheckResult
                {
                    CurrentVersion = SemanticVersion.Parse("0.1.0"),
                    Artifact = new UpdateArtifact { Version = "0.2.0" },
                },
            };
            SettingsViewModel viewModel = CreateViewModel(settings, updates: updates, tasks: tasks);
            await viewModel.CheckUpdateAsync();

            Task applying = viewModel.ApplyUpdateAsync();
            for (int i = 0; i < 200 && (tasks.GetActiveTasks().Count != 1 || tasks.GetActiveTasks()[0].Progress != 50); i++)
            {
                await Task.Delay(10);
            }

            TaskSnapshot active = Assert.Single(tasks.GetActiveTasks());
            Assert.Equal(50, active.Progress);
            Assert.True(tasks.Cancel(active.Id));
            updates.ApplyGate.TrySetResult(true);
            await applying;
            for (int i = 0; i < 200 && tasks.GetHistory().Count != 1; i++)
            {
                await Task.Delay(10);
            }

            Assert.True(updates.LastCancellationToken.IsCancellationRequested);
            Assert.Equal(TaskState.Cancelled, Assert.Single(tasks.GetHistory()).State);
            Assert.Contains("0.2.0", viewModel.UpdateStatusText);
            Assert.True(viewModel.ApplyUpdateCommand.CanExecute(null));
        }

        [Fact]
        public async Task QueuedUpdateCancellationReleasesApplyCommand()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var queueSettings = new CoreSettings(NewSettingsPath());
            queueSettings.Set("download.maxTasks", 1);
            var tasks = new TaskService(queueSettings);
            var blocker = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            tasks.Start("Blocking", async context => await blocker.Task);
            var updates = new FakeUpdateFacade
            {
                ApplyResult = true,
                Result = new UpdateCheckResult
                {
                    CurrentVersion = SemanticVersion.Parse("0.1.0"),
                    Artifact = new UpdateArtifact { Version = "0.2.0" },
                },
            };
            SettingsViewModel viewModel = CreateViewModel(settings, updates: updates, tasks: tasks);
            await viewModel.CheckUpdateAsync();
            try
            {
                Task applying = viewModel.ApplyUpdateAsync();
                for (int i = 0; i < 200 && tasks.GetTasks().Count != 2; i++)
                {
                    await Task.Delay(10);
                }

                TaskSnapshot queued = tasks.GetTasks()[0];
                Assert.Equal(TaskState.Queued, queued.State);
                Assert.True(tasks.Cancel(queued.Id));
                Task completed = await Task.WhenAny(applying, Task.Delay(5000));
                Assert.Same(applying, completed);
                await applying;
                Assert.Equal(0, updates.ApplyCount);
                Assert.True(viewModel.ApplyUpdateCommand.CanExecute(null));
            }
            finally
            {
                blocker.TrySetResult(true);
            }
        }

        [Fact]
        public async Task FailedUpdateRetryRestoresApplyingStateAndCompletes()
        {
            var settings = new CoreSettings(NewSettingsPath());
            var tasks = new TaskService((CoreSettings)null);
            var updates = new FakeUpdateFacade
            {
                ApplyResult = true,
                FirstApplyError = new InvalidOperationException("first update failed"),
                Result = new UpdateCheckResult
                {
                    CurrentVersion = SemanticVersion.Parse("0.1.0"),
                    Artifact = new UpdateArtifact { Version = "0.2.0" },
                },
            };
            SettingsViewModel viewModel = CreateViewModel(settings, updates: updates, tasks: tasks);
            await viewModel.CheckUpdateAsync();
            await viewModel.ApplyUpdateAsync();
            Assert.Equal(TaskState.Failed, Assert.Single(tasks.GetHistory()).State);
            Assert.True(viewModel.ApplyUpdateCommand.CanExecute(null));

            Assert.True(tasks.Retry(tasks.GetHistory()[0].Id));
            for (int i = 0; i < 200 && (updates.ApplyCount != 2 || tasks.GetHistory().Count != 1 || tasks.GetHistory()[0].State != TaskState.Completed); i++)
            {
                await Task.Delay(10);
            }

            Assert.Equal(TaskState.Completed, tasks.GetHistory()[0].State);
            Assert.Equal(2, updates.ApplyCount);
            Assert.True(viewModel.ApplyUpdateCommand.CanExecute(null));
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
            IJavaSettingsFacade java = null,
            ITaskService tasks = null)
        {
            return new SettingsViewModel(new InlineDispatcher(), settings, new FakeShellService(), picker, updates, java, tasks: tasks);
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

            public string LastVendor { get; private set; }
            public int LastMajor { get; private set; }

            public Task<JavaRuntimeOption> DownloadJavaAsync()
            {
                return DownloadJavaAsync("zulu", 21);
            }

            public Task<JavaRuntimeOption> DownloadJavaAsync(string vendor, int major)
            {
                DownloadCount++;
                LastVendor = vendor;
                LastMajor = major;
                return Task.FromResult(new JavaRuntimeOption("Java " + major, "downloaded-java.exe"));
            }
        }

        private sealed class FakeUpdateFacade : IUpdateFacade
        {
            public int CheckCount { get; private set; }
            public int ApplyCount { get; private set; }
            public bool ApplyResult { get; set; }
            public UpdateCheckResult Result { get; set; }
            public UpdateCheckResult LatestResult { get; private set; }
            public event Action<UpdateCheckResult> CheckCompleted;
            public TaskCompletionSource<bool> ApplyGate { get; set; }
            public TaskCompletionSource<bool> CheckGate { get; set; }
            public Exception FirstApplyError { get; set; }
            public System.Threading.CancellationToken LastCancellationToken { get; private set; }

            public Task<UpdateCheckResult> CheckForUpdateAsync()
            {
                return CheckForUpdateAsync(System.Threading.CancellationToken.None);
            }

            public async Task<UpdateCheckResult> CheckForUpdateAsync(System.Threading.CancellationToken cancellationToken)
            {
                CheckCount++;
                LastCancellationToken = cancellationToken;
                if (CheckGate != null)
                {
                    await Task.WhenAny(CheckGate.Task, Task.Delay(System.Threading.Timeout.Infinite, cancellationToken));
                }

                cancellationToken.ThrowIfCancellationRequested();
                LatestResult = Result ?? new UpdateCheckResult
                {
                    CurrentVersion = SemanticVersion.Parse("0.1.0"),
                };
                CheckCompleted?.Invoke(LatestResult);
                return LatestResult;
            }

            public async Task<bool> DownloadAndApplyAsync(UpdateCheckResult result, IProgress<double> progress, System.Threading.CancellationToken cancellationToken)
            {
                ApplyCount++;
                LastCancellationToken = cancellationToken;
                if (progress != null)
                {
                    progress.Report(0.5);
                }

                if (ApplyGate != null)
                {
                    await ApplyGate.Task;
                }

                if (FirstApplyError != null)
                {
                    Exception error = FirstApplyError;
                    FirstApplyError = null;
                    throw error;
                }

                cancellationToken.ThrowIfCancellationRequested();
                return ApplyResult;
            }
        }
    }
}
