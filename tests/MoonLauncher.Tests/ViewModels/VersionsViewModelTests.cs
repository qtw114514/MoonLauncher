using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.Tests.Game;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Ui;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class VersionsViewModelTests : IDisposable
    {
        private const string McVersion = "1.20.4";

        private readonly string _dir;

        public VersionsViewModelTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-versions-vm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task InstallThroughTasksRegistersCompletedTask()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    progress.Report(new InstallProgressInfo { Stage = "stage-a", Ratio = 0.5 });
                    WriteVersionJson(mcVersion);
                    return Task.CompletedTask;
                },
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });

            await viewModel.InstallAsync();

            TaskSnapshot snapshot = null;
            for (int i = 0; i < 200; i++)
            {
                IReadOnlyList<TaskSnapshot> all = tasks.GetTasks();
                if (all.Count > 0)
                {
                    snapshot = all[0];
                    if (snapshot.State == TaskState.Completed || snapshot.State == TaskState.Failed)
                    {
                        break;
                    }
                }

                await Task.Delay(10);
            }

            Assert.NotNull(snapshot);
            Assert.Equal(TaskState.Completed, snapshot.State);
            Assert.Contains(McVersion, snapshot.Title);
            Assert.Single(installService.InstallCalls);
            Assert.Equal(McVersion, installService.LastCustomVersionId);
            Assert.True(installService.LastAllowExisting);
        }

        [Fact]
        public async Task InstallTaskReportsRealTransferMetrics()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService
            {
                InstallHandler = async (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    progress.Report(new InstallProgressInfo
                    {
                        Stage = "download",
                        Ratio = 0.5,
                        SpeedBytesPerSecond = 2048,
                        ReceivedBytes = 512,
                        TotalBytes = 1024,
                        SourceName = "mirror.example",
                    });
                    await gate.Task;
                    WriteVersionJson(mcVersion);
                },
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks, loadManifest: false);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });

            await viewModel.InstallAsync();
            await WaitUntilAsync(() => tasks.GetActiveTasks().Count == 1 && tasks.GetActiveTasks()[0].SpeedBytesPerSecond == 2048);
            TaskSnapshot snapshot = tasks.GetActiveTasks()[0];
            Assert.Equal(512, snapshot.ReceivedBytes);
            Assert.Equal(1024, snapshot.TotalBytes);
            Assert.Equal("mirror.example", snapshot.Source);

            gate.TrySetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 1);
        }

        [Fact]
        public async Task InstallWithoutSelectionShowsMessage()
        {
            var dialogs = new FakeDialogService();
            VersionsViewModel viewModel = CreateViewModel(dialogs, new FakeInstallService());

            await viewModel.InstallAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Versions.SelectVersionFirst, shown.Item2);
            Assert.False(viewModel.IsInstalling);
        }

        [Fact]
        public async Task InstallMapsProgressAndRefreshesInstalled()
        {
            var dialogs = new FakeDialogService();
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    progress.Report(new InstallProgressInfo { Stage = "stage-a", Ratio = 0.4 });
                    progress.Report(new InstallProgressInfo { Stage = "stage-b", Ratio = 1 });
                    WriteVersionJson(mcVersion);
                    return Task.CompletedTask;
                },
            };
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });

            await viewModel.InstallAsync();

            Assert.False(viewModel.IsInstalling);
            Assert.Equal("stage-b", viewModel.InstallStage);
            Assert.Equal(100, viewModel.InstallPercent);
            var call = Assert.Single(installService.InstallCalls);
            Assert.Equal(VersionLoader.Vanilla, call.Item1);
            Assert.Equal(McVersion, call.Item2);
            Assert.True(call.Item3 == null);
            var row = Assert.Single(viewModel.Installed);
            Assert.Equal(McVersion, row.Id);
            Assert.True(row.IsComplete);
            Assert.Equal(L.Versions.LoaderNone, row.LoaderLabel);
            Assert.Empty(dialogs.Messages);
        }

        [Fact]
        public void InstalledRowWithoutCustomIconUsesDefaultAsset()
        {
            WriteVersionJson(McVersion);

            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());

            var row = Assert.Single(viewModel.Installed);
            Assert.False(row.HasIcon);
            Assert.Equal(LoaderIcons.VanillaAsset, row.IconAsset);
            Assert.True(row.HasDefaultIcon);
            Assert.False(row.HasVectorIcon);
        }

        [Fact]
        public void InstalledRowCustomIconTakesPriorityOverDefaultAsset()
        {
            WriteVersionJson(McVersion);
            byte[] icon = { 1, 2, 3, 4 };
            string versionDir = Path.Combine(_dir, "game", "versions", McVersion);
            File.WriteAllBytes(Path.Combine(versionDir, InstanceIconStore.IconFileName), icon);

            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());

            var row = Assert.Single(viewModel.Installed);
            Assert.Equal(icon, row.Icon);
            Assert.True(row.HasIcon);
            Assert.False(row.HasDefaultIcon);
            Assert.False(row.HasVectorIcon);
        }

        [Fact]
        public async Task InstallWithLoaderPassesLoaderVersion()
        {
            var dialogs = new FakeDialogService();
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    WriteVersionJson(mcVersion);
                    return Task.CompletedTask;
                },
                ListHandler = (loader, mcVersion, ct) => Task.FromResult(new List<string> { "0.15.0", "0.14.0" }),
            };
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            viewModel.SelectedLoader = viewModel.LoaderChoices[2];
            await WaitForLoaderVersions(viewModel);

            Assert.True(viewModel.HasLoaderSelected);
            Assert.Equal(3, viewModel.LoaderVersions.Count);
            Assert.Equal(string.Format(L.Versions.LoaderLatest, "0.14.0"), viewModel.LoaderVersions[0].Label);
            viewModel.SelectedLoaderVersion = viewModel.LoaderVersions[2];

            await viewModel.InstallAsync();

            var call = Assert.Single(installService.InstallCalls);
            Assert.Equal(VersionLoader.NeoForge, call.Item1);
            Assert.Equal("0.14.0", call.Item3);
        }

        [Fact]
        public async Task InstallFailureShowsDialogAndStopsInstalling()
        {
            var dialogs = new FakeDialogService();
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                    Task.FromException(new InvalidOperationException("boom")),
            };
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });

            await viewModel.InstallAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal("boom", shown.Item2);
            Assert.False(viewModel.IsInstalling);
            Assert.Empty(viewModel.Installed);
        }

        [Fact]
        public async Task CancelInstallMarksCancelled()
        {
            var dialogs = new FakeDialogService();
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    progress.Report(new InstallProgressInfo { Stage = "stage-a", Ratio = 0.1 });
                    return Task.Delay(Timeout.InfiniteTimeSpan, ct);
                },
            };
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });

            Task running = viewModel.InstallAsync();
            viewModel.CancelInstallCommand.Execute(null);
            await running;

            Assert.False(viewModel.IsInstalling);
            Assert.Equal(L.Versions.InstallCancelled, viewModel.StatusText);
            Assert.Empty(viewModel.Installed);
        }

        [Fact]
        public async Task DeleteConfirmedRemovesVersion()
        {
            WriteVersionJson(McVersion);
            var dialogs = new FakeDialogService { ConfirmResult = true };
            var installService = new FakeInstallService
            {
                DeleteHandler = id =>
                {
                    string versionDir = Path.Combine(_dir, "game", "versions", id);
                    Directory.Delete(versionDir, true);
                },
            };
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService);
            var row = Assert.Single(viewModel.Installed);

            await viewModel.DeleteVersionAsync();

            Assert.Equal(McVersion, Assert.Single(installService.DeleteCalls));
            Assert.Empty(viewModel.Installed);
        }

        [Fact]
        public async Task DeleteCancelledKeepsVersion()
        {
            WriteVersionJson(McVersion);
            var dialogs = new FakeDialogService { ConfirmResult = false };
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService);

            await viewModel.DeleteVersionAsync();

            Assert.Empty(installService.DeleteCalls);
            Assert.Single(viewModel.Installed);
        }

        [Fact]
        public async Task DeleteRunningVersionShowsErrorBeforeConfirmation()
        {
            WriteVersionJson(McVersion);
            var http = new FakeHttpClient();
            string gameDir = Path.Combine(_dir, "game");
            var installService = new InstallService(
                http,
                new RacingDownloader((url, ct) => Task.FromResult<Stream>(new MemoryStream())),
                new Downloader(http, null),
                gameDir,
                null,
                null)
            {
                IsVersionRunning = id => id == McVersion,
            };
            var dialogs = new FakeDialogService { ConfirmResult = true };
            var viewModel = new VersionsViewModel(
                new InlineDispatcher(),
                new GameRepo(gameDir),
                new VersionList(http, null, null),
                installService,
                new FakeShellService(),
                dialogs);
            viewModel.SelectedVersion = Assert.Single(viewModel.Installed);

            await viewModel.DeleteVersionAsync();

            Assert.Empty(dialogs.Confirms);
            Assert.Equal(L.Launch.InstanceRunning, Assert.Single(dialogs.Messages).Item2);
            Assert.True(Directory.Exists(Path.Combine(gameDir, "versions", McVersion)));
        }

        [Fact]
        public void OpenFolderUsesVersionDirectory()
        {
            WriteVersionJson(McVersion);
            var shell = new FakeShellService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService(), shell);

            viewModel.OpenFolderCommand.Execute(null);

            string opened = Assert.Single(shell.OpenedFolders);
            Assert.Equal(Path.Combine(_dir, "game", "versions", McVersion), opened);
        }

        [Fact]
        public void ApplyFilterReleaseKeepsOnlyReleases()
        {
            var entries = Manifest();

            List<VersionEntry> filtered = VersionsViewModel.ApplyFilter(entries, "release", string.Empty);

            Assert.Equal(2, filtered.Count);
            Assert.All(filtered, e => Assert.Equal("release", e.Type));
        }

        [Fact]
        public void ApplyFilterSnapshotKeepsOnlySnapshots()
        {
            var entries = Manifest();

            List<VersionEntry> filtered = VersionsViewModel.ApplyFilter(entries, "snapshot", string.Empty);

            var entry = Assert.Single(filtered);
            Assert.Equal("24w01a", entry.Id);
        }

        [Fact]
        public void ApplyFilterSearchMatchesIdCaseInsensitively()
        {
            var entries = Manifest();

            List<VersionEntry> filtered = VersionsViewModel.ApplyFilter(entries, "all", "1.20");

            Assert.Equal(2, filtered.Count);
            Assert.Equal("1.20.4", filtered[0].Id);
            Assert.Equal("1.20.3", filtered[1].Id);
        }

        [Fact]
        public void ApplyFilterCombinesTypeAndSearch()
        {
            var entries = Manifest();

            List<VersionEntry> filtered = VersionsViewModel.ApplyFilter(entries, "release", "1.20.3");

            var entry = Assert.Single(filtered);
            Assert.Equal("1.20.3", entry.Id);
        }

        private static List<VersionEntry> Manifest()
        {
            return new List<VersionEntry>
            {
                new VersionEntry { Id = "1.20.4", Type = "release" },
                new VersionEntry { Id = "1.20.3", Type = "release" },
                new VersionEntry { Id = "24w01a", Type = "snapshot" },
            };
        }

        private static async Task WaitForLoaderVersions(VersionsViewModel viewModel)
        {
            for (int i = 0; i < 100 && viewModel.IsLoadingLoaderVersions; i++)
            {
                await Task.Delay(10);
            }
        }

        private void WriteVersionJson(string versionId)
        {
            string versionDir = Path.Combine(_dir, "game", "versions", versionId);
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, versionId + ".json"), "{\"id\":\"" + versionId + "\"}");
            File.WriteAllText(Path.Combine(versionDir, versionId + ".jar"), string.Empty);
        }


        [Fact]
        public async Task InstallDialogHidesUnsupportedLoadersAndLabelsLatestVersion()
        {
            var installService = new FakeInstallService
            {
                ListHandler = (loader, mcVersion, ct) =>
                {
                    if (loader == VersionLoader.Fabric)
                    {
                        return Task.FromResult(new List<string> { "0.16.0", "0.15.0" });
                    }

                    if (loader == VersionLoader.Quilt)
                    {
                        return Task.FromException<List<string>>(new IOException("empty", new FormatException("empty")));
                    }

                    if (loader == VersionLoader.OptiFine)
                    {
                        return Task.FromException<List<string>>(new InvalidOperationException("no version"));
                    }

                    return Task.FromResult(new List<string>());
                },
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);

            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            await WaitUntilAsync(() => viewModel.InstallLoaderChoices.Count == 2);

            Assert.Equal(VersionLoader.Vanilla, viewModel.InstallLoaderChoices[0].Loader);
            Assert.Equal(VersionLoader.Fabric, viewModel.InstallLoaderChoices[1].Loader);
            viewModel.SelectedLoader = viewModel.InstallLoaderChoices[1];
            await WaitForLoaderVersions(viewModel);
            Assert.Equal(string.Format(L.Versions.LoaderLatest, "0.16.0"), viewModel.LoaderVersions[0].Label);
        }

        [Fact]
        public async Task InstallDialogKeepsLoaderWhenAvailabilityCheckFails()
        {
            var installService = new FakeInstallService
            {
                ListHandler = (loader, mcVersion, ct) => loader == VersionLoader.Forge
                    ? Task.FromException<List<string>>(new IOException("offline"))
                    : Task.FromResult(new List<string>()),
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);

            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            await WaitUntilAsync(() => viewModel.InstallLoaderChoices.Count == 2);

            Assert.Equal(VersionLoader.Vanilla, viewModel.InstallLoaderChoices[0].Loader);
            Assert.Equal(VersionLoader.Forge, viewModel.InstallLoaderChoices[1].Loader);
        }

        [Fact]
        public async Task InstallDialogIgnoresStaleAvailabilityResults()
        {
            var oldQueries = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService
            {
                ListHandler = (loader, mcVersion, ct) => mcVersion == "old"
                    ? oldQueries.Task
                    : Task.FromResult(loader == VersionLoader.Fabric ? new List<string> { "0.16.0" } : new List<string>()),
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);

            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = "old", Type = "release" }));
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            await WaitUntilAsync(() => viewModel.InstallLoaderChoices.Count == 2);
            oldQueries.TrySetResult(new List<string> { "stale" });
            await Task.Delay(50);

            Assert.Equal(VersionLoader.Vanilla, viewModel.InstallLoaderChoices[0].Loader);
            Assert.Equal(VersionLoader.Fabric, viewModel.InstallLoaderChoices[1].Loader);
            Assert.Equal(2, viewModel.InstallLoaderChoices.Count);
        }

        [Fact]
        public async Task ForgeLatestLabelUsesLastMetadataEntry()
        {
            var installService = new FakeInstallService
            {
                ListHandler = (loader, mcVersion, ct) => Task.FromResult(new List<string> { "36.0.0", "36.1.0" }),
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            viewModel.SelectedLoader = viewModel.LoaderChoices[1];
            await WaitForLoaderVersions(viewModel);

            Assert.Equal(string.Format(L.Versions.LoaderLatest, "36.1.0"), viewModel.LoaderVersions[0].Label);
        }

        [Fact]
        public void OpenInstallDialogSelectsVersionAndPrefillsName()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());
            var entry = new VersionEntry { Id = McVersion, Type = "release" };
            var row = Row(entry);

            viewModel.OpenInstallDialog(row);

            Assert.True(viewModel.IsInstallDialogOpen);
            Assert.Same(row, viewModel.SelectedAvailableVersion);
            Assert.Equal(McVersion, viewModel.InstallDialogVersionName);
            Assert.Contains(McVersion, viewModel.InstallDialogTitle);

            viewModel.CloseInstallDialogCommand.Execute(null);

            Assert.False(viewModel.IsInstallDialogOpen);
        }

        [Fact]
        public void InstallLoaderChoicesEndWithOptiFine()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());

            List<VersionLoader> loaders = new List<VersionLoader>();
            for (int i = 0; i < viewModel.InstallLoaderChoices.Count; i++)
            {
                loaders.Add(viewModel.InstallLoaderChoices[i].Loader);
            }

            Assert.Equal(new[] { VersionLoader.Vanilla, VersionLoader.Fabric, VersionLoader.Forge, VersionLoader.NeoForge, VersionLoader.Quilt, VersionLoader.OptiFine, VersionLoader.LiteLoader }, loaders);
        }

        [Fact]
        public void LoaderSelectionDrivesDialogSections()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());

            Assert.True(viewModel.ShowOptifine);
            Assert.False(viewModel.ShowFabricApi);
            Assert.False(viewModel.ShowLoaderVersion);

            VersionsViewModel.LoaderOption fabric = null;
            for (int i = 0; i < viewModel.InstallLoaderChoices.Count; i++)
            {
                if (viewModel.InstallLoaderChoices[i].Loader == VersionLoader.Fabric)
                {
                    fabric = viewModel.InstallLoaderChoices[i];
                }
            }

            Assert.NotNull(fabric);
            viewModel.SelectedLoader = fabric;

            Assert.False(viewModel.ShowOptifine);
            Assert.True(viewModel.ShowFabricApi);
            Assert.True(viewModel.ShowLoaderVersion);
            Assert.True(fabric.IsSelected);
        }


        [Fact]
        public async Task StartInstallNotifiesToastAndOpensDrawer()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());
            var entry = new VersionEntry { Id = McVersion, Type = "release" };
            string toast = null;
            bool drawerOpened = false;
            viewModel.ToastRequested = message => toast = message;
            viewModel.OpenTaskDrawerRequested = () => drawerOpened = true;
            viewModel.OpenInstallDialog(Row(entry));

            viewModel.StartInstallCommand.Execute(null);
            await Task.Delay(100);

            Assert.True(drawerOpened);
            Assert.NotNull(toast);
            Assert.Contains(McVersion, toast);
            Assert.False(viewModel.IsInstallDialogOpen);
        }


        [Fact]
        public void SwitchingLoaderRenamesInstallVersion()
        {
            var installService = new FakeInstallService
            {
                ListHandler = (loader, mcVersion, ct) => Task.FromResult(new List<string> { "0.16.0" }),
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            var entry = new VersionEntry { Id = McVersion, Type = "release" };
            viewModel.OpenInstallDialog(Row(entry));

            VersionsViewModel.LoaderOption fabric = null;
            for (int i = 0; i < viewModel.InstallLoaderChoices.Count; i++)
            {
                if (viewModel.InstallLoaderChoices[i].Loader == VersionLoader.Fabric)
                {
                    fabric = viewModel.InstallLoaderChoices[i];
                }
            }

            viewModel.SelectLoaderCommand.Execute(fabric);

            Assert.Equal(McVersion + " Fabric", viewModel.InstallDialogVersionName);
        }


        [Fact]
        public void OpenInstallDialogUsesInstallPageHookAndKeepsAutoNaming()
        {
            var installService = new FakeInstallService
            {
                DetailsHandler = (loader, mcVersion) => Task.FromResult(new List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>
                {
                    new MoonLauncher.Core.Game.Loaders.LoaderVersionInfo { Version = "47.2.0", Label = "47.2.0", IsStable = true },
                }),
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            var navigation = new RecordingNavigation();
            var page = new InstallGameViewModel(viewModel, navigation);
            viewModel.OpenInstallPageRequested = page.Open;
            var row = Row(new VersionEntry { Id = McVersion, Type = "release" });

            page.Open(row);

            Assert.Same(row, viewModel.SelectedAvailableVersion);
            Assert.False(viewModel.IsInstallDialogOpen);
            Assert.Equal(PageKeys.Install, navigation.CurrentPageKey);
            viewModel.LoaderSelection.SelectLoaderCommand.Execute(
                viewModel.LoaderSelection.Cards.Single(c => c.Loader == VersionLoader.Forge));
            Assert.Equal(McVersion + " Forge", viewModel.InstallDialogVersionName);

            page.BackCommand.Execute(null);
            Assert.Equal(1, navigation.BackCalls);
        }

        private sealed class RecordingNavigation : INavigationService
        {
            public int BackCalls { get; private set; }
            public string CurrentPageKey { get; private set; }
            public bool CanGoBack { get { return BackCalls == 0; } }
            public event Action CurrentPageChanged { add { } remove { } }
            public void NavigateTo(string pageKey) { CurrentPageKey = pageKey; }
            public void Back() { BackCalls++; }
        }

        [Fact]
        public void ReopeningInstallDialogResetsToggles()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());
            var entry = new VersionEntry { Id = McVersion, Type = "release" };
            viewModel.OpenInstallDialog(Row(entry));
            viewModel.WithFabricApi = false;
            viewModel.WithOptiFine = true;
            viewModel.CloseInstallDialog();

            viewModel.OpenInstallDialog(Row(entry));

            Assert.True(viewModel.WithFabricApi);
            Assert.False(viewModel.WithOptiFine);
        }

        [Fact]
        public void OptiFineToggleUpdatesOnlyAutomaticDialogName()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));

            viewModel.WithOptiFine = true;
            Assert.Equal(McVersion + " OptiFine", viewModel.InstallDialogVersionName);
            viewModel.WithOptiFine = false;
            Assert.Equal(McVersion, viewModel.InstallDialogVersionName);

            viewModel.InstallDialogVersionName = "My instance";
            viewModel.WithOptiFine = true;
            Assert.Equal("My instance", viewModel.InstallDialogVersionName);
        }

        [Fact]
        public async Task DirectInstallIgnoresClosedDialogName()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            viewModel.InstallDialogVersionName = "Stale name";
            viewModel.CloseInstallDialog();

            await viewModel.InstallAsync();

            Assert.Equal(McVersion, installService.LastCustomVersionId);
            Assert.True(installService.LastAllowExisting);
        }

        [Fact]
        public void DialogInstallPassesCapturedCustomName()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            viewModel.InstallDialogVersionName = "Dialog name";

            viewModel.StartInstallCommand.Execute(null);

            Assert.Equal("Dialog name", installService.LastCustomVersionId);
            Assert.False(installService.LastAllowExisting);
        }

        [Fact]
        public async Task ClosingInstallDialogDuringLoaderFetchAbortsPendingStart()
        {
            var loaderGate = new TaskCompletionSource<List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService
            {
                DetailsHandler = (loader, mc) => loaderGate.Task,
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));

            viewModel.StartInstallCommand.Execute(null);
            viewModel.CloseInstallDialog();
            loaderGate.TrySetResult(new List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>());
            await Task.Delay(50);

            Assert.Empty(installService.InstallCalls);
        }

        [Fact]
        public async Task FailedInstallUnsubscribesTaskChangedHandler()
        {
            var inner = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var tasks = new CountingTaskService(inner);
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mc, lv, p, ct) => Task.FromException(new InvalidOperationException("boom")),
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });

            await viewModel.InstallAsync();
            await WaitUntilAsync(() => inner.GetHistory().Count == 1 && !viewModel.IsInstalling);

            Assert.Equal(0, tasks.SubscriberCount);
        }

        [Fact]
        public async Task DefaultDialogInstallPassesDisplayedNameAndAllowsExisting()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            string displayedName = viewModel.InstallDialogVersionName;
            string installDialogTarget = viewModel.InstallDialogTarget;

            viewModel.StartInstallCommand.Execute(null);
            await WaitUntilAsync(() => installService.InstallCalls.Count == 1);

            Assert.Equal(McVersion, displayedName);
            Assert.Equal(displayedName, installService.LastCustomVersionId);
            Assert.EndsWith("/versions/" + displayedName, installDialogTarget, StringComparison.Ordinal);
            Assert.True(installService.LastAllowExisting);
        }

        [Fact]
        public async Task LoaderDefaultDialogInstallPassesDisplayedNameAndAllowsExisting()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Fabric);
            await WaitForLoaderVersions(viewModel);
            string displayedName = viewModel.InstallDialogVersionName;
            string installDialogTarget = viewModel.InstallDialogTarget;

            viewModel.StartInstallCommand.Execute(null);
            await WaitUntilAsync(() => installService.InstallCalls.Count == 1);

            Assert.Equal(McVersion + " " + L.Versions.LoaderFabric, displayedName);
            Assert.Equal(displayedName, installService.LastCustomVersionId);
            Assert.EndsWith("/versions/" + displayedName, installDialogTarget, StringComparison.Ordinal);
            Assert.True(installService.LastAllowExisting);
        }

        [Fact]
        public async Task ExplicitDefaultDialogNamePassesCustomName()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            viewModel.InstallDialogVersionName = McVersion;

            viewModel.StartInstallCommand.Execute(null);
            await WaitUntilAsync(() => installService.InstallCalls.Count == 1);

            Assert.Equal(McVersion, installService.LastCustomVersionId);
            Assert.False(installService.LastAllowExisting);
        }

        [Fact]
        public void OptiFineToggleKeepsExplicitDefaultDialogName()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
            viewModel.InstallDialogVersionName = McVersion;

            viewModel.WithOptiFine = true;

            Assert.Equal(McVersion, viewModel.InstallDialogVersionName);
        }

        [Fact]
        public async Task SanitizedInstallTargetsShareDuplicateLock()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) => gate.Task,
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks);
            try
            {
                viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
                viewModel.InstallDialogVersionName = "same/name";
                viewModel.StartInstallCommand.Execute(null);
                await WaitUntilAsync(() => installService.InstallCalls.Count == 1);
                viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));
                viewModel.InstallDialogVersionName = "same\\name";

                viewModel.StartInstallCommand.Execute(null);

                Assert.Single(installService.InstallCalls);
            }
            finally
            {
                gate.TrySetResult(true);
            }
        }

        [Fact]
        public async Task AvailableListShowsAllFilteredVersionsWithoutPaging()
        {
            VersionsViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeInstallService(), http: FakeHttp(ManifestJson(45)));
            await WaitForAvailableVersions(viewModel);

            Assert.Equal(45, viewModel.AvailableVersions.Count);
            Assert.Equal("v0", viewModel.AvailableVersions[0].Id);
            Assert.Equal("v44", viewModel.AvailableVersions[44].Id);
            Assert.Contains("45", viewModel.GameCountText);
        }

        [Fact]
        public async Task SearchNarrowsAndRestoresFullList()
        {
            VersionsViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeInstallService(), http: FakeHttp(ManifestJson(45)));
            await WaitForAvailableVersions(viewModel);

            viewModel.SearchText = "v40";
            var row = Assert.Single(viewModel.AvailableVersions);
            Assert.Equal("v40", row.Id);

            viewModel.SearchText = string.Empty;
            Assert.Equal(45, viewModel.AvailableVersions.Count);
        }

        [Fact]
        public async Task SelectionClearedWhenVersionLeavesFilter()
        {
            VersionsViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeInstallService(), http: FakeHttp(ManifestJson(45)));
            await WaitForAvailableVersions(viewModel);

            viewModel.SelectedAvailableVersion = viewModel.AvailableVersions[0];
            viewModel.SearchText = "v20";
            Assert.Null(viewModel.SelectedAvailableVersion);

            viewModel.SearchText = string.Empty;
            Assert.Equal(45, viewModel.AvailableVersions.Count);
            Assert.Null(viewModel.SelectedAvailableVersion);
        }

        [Fact]
        public async Task FilterChangeUpdatesAvailableListAndCount()
        {
            VersionsViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeInstallService(), http: FakeHttp(ManifestJson(45)));
            await WaitForAvailableVersions(viewModel);

            viewModel.SearchText = "v0";

            var row = Assert.Single(viewModel.AvailableVersions);
            Assert.Equal("v0", row.Id);
            Assert.Contains("1", viewModel.GameCountText);
        }

        private const string BmclManifestUrl = "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json";

        [Fact]
        public async Task WithOptiFineOnVanillaInstallsOptiFineLoader()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            viewModel.WithOptiFine = true;

            await viewModel.InstallAsync();

            var call = Assert.Single(installService.InstallCalls);
            Assert.Equal(VersionLoader.OptiFine, call.Item1);
            Assert.Empty(installService.FabricApiCalls);
        }

        [Fact]
        public void ForgeSelectionShowsOptiFineToggleAndResetsWhenSwitchingToFabric()
        {
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService());
            viewModel.OpenInstallDialog(Row(new VersionEntry { Id = McVersion, Type = "release" }));

            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Forge);
            Assert.True(viewModel.ShowOptifine);

            viewModel.WithOptiFine = true;
            Assert.Equal(McVersion + " Forge OptiFine", viewModel.InstallDialogVersionName);

            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Fabric);
            Assert.False(viewModel.ShowOptifine);
            Assert.False(viewModel.WithOptiFine);
            Assert.Equal(McVersion + " Fabric", viewModel.InstallDialogVersionName);
        }

        [Fact]
        public async Task WithOptiFineOnForgeInstallsForgeWithOptiFineFlag()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Forge);
            viewModel.WithOptiFine = true;

            await viewModel.InstallAsync();

            var call = Assert.Single(installService.InstallCalls);
            Assert.Equal(VersionLoader.Forge, call.Item1);
            Assert.True(installService.LastWithOptiFine);
            Assert.Equal(McVersion + " Forge OptiFine", installService.LastCustomVersionId);
        }

        [Fact]
        public async Task FabricInstallWithFabricApiDownloadsMod()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Fabric);
            await WaitForLoaderVersions(viewModel);

            await viewModel.InstallAsync();

            Assert.Equal(VersionLoader.Fabric, Assert.Single(installService.InstallCalls).Item1);
            var apiCall = Assert.Single(installService.FabricApiCalls);
            Assert.Equal(McVersion, apiCall.Item1);
            Assert.Equal(McVersion + " " + L.Versions.LoaderFabric, apiCall.Item2);
        }

        [Fact]
        public async Task FabricInstallWithToggleOffSkipsFabricApi()
        {
            var installService = new FakeInstallService();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Fabric);
            await WaitForLoaderVersions(viewModel);
            viewModel.WithFabricApi = false;

            await viewModel.InstallAsync();

            Assert.Single(installService.InstallCalls);
            Assert.Empty(installService.FabricApiCalls);
        }

        [Fact]
        public async Task FabricApiFailureKeepsInstalledGame()
        {
            var dialogs = new FakeDialogService();
            var installService = new FakeInstallService
            {
                FabricApiHandler = (mc, id, ct) => Task.FromException(new InvalidOperationException("api boom")),
            };
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Fabric);
            await WaitForLoaderVersions(viewModel);

            await viewModel.InstallAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Contains("api boom", shown.Item2);
            Assert.False(viewModel.IsInstalling);
            Assert.Equal(string.Format(L.Versions.InstallDone, McVersion + " " + L.Versions.LoaderFabric), viewModel.StatusText);
        }

        [Fact]
        public async Task SwitchingLoaderKeepsListAndSelection()
        {
            VersionsViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeInstallService(), http: FakeHttp(ManifestJson(45)));
            await WaitForAvailableVersions(viewModel);
            viewModel.SelectedAvailableVersion = viewModel.AvailableVersions[25];
            string selectedId = viewModel.SelectedAvailableVersion.Id;

            viewModel.SelectedLoader = LoaderChoice(viewModel, VersionLoader.Forge);

            Assert.Equal(45, viewModel.AvailableVersions.Count);
            Assert.NotNull(viewModel.SelectedAvailableVersion);
            Assert.Equal(selectedId, viewModel.SelectedAvailableVersion.Id);
            Assert.Equal(selectedId, viewModel.AvailableVersions[25].Id);
        }

        [Fact]
        public async Task ManifestFailureShowsFailureStateAndRetryRecovers()
        {
            var http = new FakeHttpClient();
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService(), http: http);
            for (int i = 0; i < 200 && !viewModel.IsManifestFailed; i++)
            {
                await Task.Delay(10);
            }

            Assert.True(viewModel.IsManifestFailed);
            Assert.False(viewModel.IsGameEmpty);
            Assert.False(string.IsNullOrEmpty(viewModel.StatusText));

            http.Texts[BmclManifestUrl] = ManifestJson(3);
            await viewModel.LoadManifestAsync(true);

            Assert.False(viewModel.IsManifestFailed);
            Assert.Equal(3, viewModel.AvailableVersions.Count);
        }

        private static VersionsViewModel.LoaderOption LoaderChoice(VersionsViewModel viewModel, VersionLoader loader)
        {
            for (int i = 0; i < viewModel.LoaderChoices.Count; i++)
            {
                if (viewModel.LoaderChoices[i].Loader == loader)
                {
                    return viewModel.LoaderChoices[i];
                }
            }

            return null;
        }

        private static FakeHttpClient FakeHttp(string manifestJson)
        {
            var http = new FakeHttpClient();
            http.Texts[BmclManifestUrl] = manifestJson;
            return http;
        }

        private static string ManifestJson(int count)
        {
            var builder = new StringBuilder();
            builder.Append("{\"versions\":[");
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                builder.Append("{\"id\":\"v").Append(i)
                    .Append("\",\"type\":\"release\",\"releaseTime\":\"2023-01-01T00:00:00+00:00\"}");
            }

            builder.Append("]}");
            return builder.ToString();
        }

        private static async Task WaitForAvailableVersions(VersionsViewModel viewModel)
        {
            for (int i = 0; i < 200 && viewModel.AvailableVersions.Count == 0; i++)
            {
                await Task.Delay(10);
            }
        }

        [Fact]
        public async Task DuplicateInstallTargetIsRejectedWhileTaskIsActive()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var dialogs = new FakeDialogService();
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) => gate.Task,
            };
            VersionsViewModel viewModel = CreateViewModel(dialogs, installService, null, tasks);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            try
            {
                await viewModel.InstallAsync();
                await WaitUntilAsync(() => installService.InstallCalls.Count == 1);
                await viewModel.InstallAsync();

                Assert.Single(installService.InstallCalls);
                Assert.Equal(L.Tasks.DuplicateTarget, Assert.Single(dialogs.Messages).Item2);
                Assert.Single(tasks.GetActiveTasks());
            }
            finally
            {
                gate.TrySetResult(true);
            }

            await WaitUntilAsync(() => tasks.GetHistory().Count == 1 && !viewModel.IsInstalling);
            Assert.False(viewModel.IsInstalling);
        }

        [Fact]
        public async Task DifferentInstallTargetsRunInParallel()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var firstGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                    mcVersion == McVersion ? firstGate.Task : secondGate.Task,
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            await viewModel.InstallAsync();
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = "1.20.3", Type = "release" });
            await viewModel.InstallAsync();

            await WaitUntilAsync(() => installService.InstallCalls.Count == 2);
            Assert.Equal(2, tasks.GetActiveTasks().Count);
            Assert.True(viewModel.IsInstalling);

            firstGate.SetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 1);
            Assert.True(viewModel.IsInstalling);
            secondGate.SetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 2);
            Assert.False(viewModel.IsInstalling);
        }

        [Fact]
        public async Task PageCancelCancelsAllParallelGameTasks()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var firstGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tokens = new List<CancellationToken>();
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    lock (tokens)
                    {
                        tokens.Add(ct);
                    }

                    return mcVersion == McVersion ? firstGate.Task : secondGate.Task;
                },
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            await viewModel.InstallAsync();
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = "1.20.3", Type = "release" });
            await viewModel.InstallAsync();
            await WaitUntilAsync(() => tokens.Count == 2);

            viewModel.CancelInstallCommand.Execute(null);

            Assert.All(tokens, token => Assert.True(token.IsCancellationRequested));
            firstGate.SetResult(true);
            secondGate.SetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 2);
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            for (int i = 0; i < 1500 && !condition(); i++)
            {
                await Task.Delay(10);
            }

            Assert.True(condition());
        }

        private static VersionsViewModel.AvailableVersionRow Row(VersionEntry entry)
        {
            return new VersionsViewModel.AvailableVersionRow(entry, LoaderIcons.Vanilla);
        }

        [Fact]
        public async Task GameInstallTaskCanPauseAtCheckpoint()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var continueWork = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService();
            installService.InstallHandler = async (loader, mcVersion, loaderVersion, progress, ct) =>
            {
                entered.TrySetResult(true);
                await continueWork.Task;
                installService.LastCheckpoint();
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks, loadManifest: false);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });

            await viewModel.InstallAsync();
            await entered.Task;
            TaskSnapshot snapshot = Assert.Single(tasks.GetActiveTasks());
            Assert.True(snapshot.CanPause);
            Assert.True(tasks.Pause(snapshot.Id));
            continueWork.TrySetResult(true);
            await Task.Delay(100);
            Assert.Empty(tasks.GetHistory());

            Assert.True(tasks.Resume(snapshot.Id));
            await WaitUntilAsync(() => tasks.GetHistory().Count == 1);
            Assert.Equal(TaskState.Completed, tasks.GetHistory()[0].State);
        }

        [Fact]
        public async Task ParallelGameTasksKeepIndependentProgressAndAggregatePageProgress()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var firstGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var installService = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    progress.Report(new InstallProgressInfo { Stage = mcVersion, Ratio = mcVersion == McVersion ? 0.2 : 0.8 });
                    return mcVersion == McVersion ? firstGate.Task : secondGate.Task;
                },
            };
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), installService, null, tasks, loadManifest: false);
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = McVersion, Type = "release" });
            await viewModel.InstallAsync();
            viewModel.SelectedAvailableVersion = Row(new VersionEntry { Id = "1.20.3", Type = "release" });
            await viewModel.InstallAsync();

            await WaitUntilAsync(() =>
            {
                IReadOnlyList<TaskSnapshot> active = tasks.GetActiveTasks();
                return viewModel.InstallPercent == 50
                    && active.Count == 2
                    && active[0].Progress > 0
                    && active[1].Progress > 0;
            });
            Assert.Contains(tasks.GetActiveTasks(), task => task.Progress == 20 && task.Detail == McVersion);
            Assert.Contains(tasks.GetActiveTasks(), task => task.Progress == 80 && task.Detail == "1.20.3");

            firstGate.TrySetResult(true);
            secondGate.TrySetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 2);
        }

        [Fact]
        public async Task FirstDownloadNavigationLoadsManifestOnceAndConstructorStaysIdle()
        {
            var http = FakeHttp(ManifestJson(3));
            VersionsViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeInstallService(), http: http, loadManifest: false);
            Assert.Empty(http.RequestedUrls);
            var navigation = new FakeNavigation();
            var main = new MainViewModel(new InlineDispatcher(), navigation);
            main.AttachDownload(viewModel);
            main.RegisterPage(PageKeys.Download, () => viewModel);

            navigation.NavigateTo(PageKeys.Download);
            await WaitUntilAsync(() => viewModel.AvailableVersions.Count == 3);
            navigation.NavigateTo(PageKeys.Download);
            await viewModel.EnsureManifestLoaded();

            int requests = 0;
            for (int i = 0; i < http.RequestedUrls.Count; i++)
            {
                if (http.RequestedUrls[i] == BmclManifestUrl)
                {
                    requests++;
                }
            }

            Assert.Equal(1, requests);
        }

        [Fact]
        public void SelectWorldDownloadSectionSwitchesOuterSection()
        {
            var dialogs = new FakeDialogService();
            var viewModel = CreateViewModel(dialogs, new FakeInstallService(), loadManifest: false);

            viewModel.SelectSection("world");

            Assert.Equal("world", viewModel.DownloadSection);
            Assert.True(viewModel.IsResourceDownload);
            Assert.False(viewModel.IsGameDownload);
        }

        private VersionsViewModel CreateViewModel(FakeDialogService dialogs, FakeInstallService installService,
            FakeShellService shell = null, ITaskService tasks = null, FakeHttpClient http = null, bool loadManifest = true)
        {
            string gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(gameDir);
            var viewModel = new VersionsViewModel(
                new InlineDispatcher(),
                new GameRepo(gameDir),
                new VersionList(http ?? new FakeHttpClient(), null, null),
                installService,
                shell ?? new FakeShellService(),
                dialogs,
                tasks);
            if (loadManifest)
            {
                Task load = viewModel.EnsureManifestLoaded();
            }

            return viewModel;
        }

        private sealed class FakeNavigation : INavigationService
        {
            public event Action CurrentPageChanged;

            public string CurrentPageKey { get; private set; }

            public bool CanGoBack
            {
                get { return false; }
            }

            public void NavigateTo(string pageKey)
            {
                CurrentPageKey = pageKey;
                Action handler = CurrentPageChanged;
                if (handler != null)
                {
                    handler();
                }
            }

            public void Back()
            {
            }

        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread
            {
                get { return true; }
            }

            public void Post(Action action)
            {
                action();
            }

            public void Send(Action action)
            {
                action();
            }
        }

        private sealed class FakeInstallService : IInstallService
        {
            public readonly List<Tuple<VersionLoader, string, string>> InstallCalls =
                new List<Tuple<VersionLoader, string, string>>();
            public readonly List<string> DeleteCalls = new List<string>();
            public readonly List<Tuple<string, string>> FabricApiCalls = new List<Tuple<string, string>>();

            public Func<VersionLoader, string, string, IProgress<InstallProgressInfo>, CancellationToken, Task> InstallHandler;
            public Func<VersionLoader, string, CancellationToken, Task<List<string>>> ListHandler;
            public Func<string, string, CancellationToken, Task> FabricApiHandler;
            public Action<string> DeleteHandler;
            public Action LastCheckpoint;

            public string LastCustomVersionId;
            public bool LastAllowExisting;
            public bool LastWithOptiFine;

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null)
            {
                return InstallAsync(loader, mcVersion, loaderVersion, null, progress, cancellationToken, checkpoint);
            }

            public async Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false)
            {
                InstallCalls.Add(Tuple.Create(loader, mcVersion, loaderVersion));
                LastCustomVersionId = customVersionId;
                LastAllowExisting = allowExisting;
                LastWithOptiFine = withOptiFine;
                LastCheckpoint = checkpoint;
                if (InstallHandler != null)
                {
                    await InstallHandler(loader, mcVersion, loaderVersion, progress, cancellationToken);
                }

                return string.IsNullOrWhiteSpace(customVersionId) ? mcVersion : customVersionId;
            }

            public Func<VersionLoader, string, Task<List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>>> DetailsHandler { get; set; }
            public MoonLauncher.Core.Game.Loaders.LoaderInstallOptions LastOptions;
            public VersionLoader? LastOptionsLoader;
            public string LastOptionsVersion;

            public async Task<string> InstallWithOptionsAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, MoonLauncher.Core.Game.Loaders.LoaderInstallOptions options = null)
            {
                InstallCalls.Add(Tuple.Create(loader, mcVersion, loaderVersion));
                LastCustomVersionId = customVersionId;
                LastAllowExisting = allowExisting;
                LastWithOptiFine = options != null && options.WithOptiFine;
                LastOptions = options;
                LastOptionsLoader = loader;
                LastOptionsVersion = loaderVersion;
                if (InstallHandler != null)
                {
                    await InstallHandler(loader, mcVersion, loaderVersion, progress, cancellationToken);
                }

                return string.IsNullOrWhiteSpace(customVersionId) ? mcVersion : customVersionId;
            }

            public Task<List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                if (DetailsHandler != null)
                {
                    return DetailsHandler(loader, mcVersion);
                }

                return Task.FromResult(new List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>());
            }

            public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public void RemoveOptiFineMod(string versionId, VersionLoader loader)
            {
            }

            public Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                if (ListHandler == null)
                {
                    return Task.FromResult(new List<string>());
                }

                return ListHandler(loader, mcVersion, cancellationToken);
            }

            public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
            {
                FabricApiCalls.Add(Tuple.Create(mcVersion, versionId));
                return FabricApiHandler == null ? Task.CompletedTask : FabricApiHandler(mcVersion, versionId, cancellationToken);
            }

            public Task DeleteVersionAsync(string versionId)
            {
                DeleteCalls.Add(versionId);
                if (DeleteHandler != null)
                {
                    DeleteHandler(versionId);
                }

                return Task.CompletedTask;
            }
        }

        private sealed class FakeShellService : IShellService
        {
            public readonly List<string> OpenedFolders = new List<string>();

            public void OpenUrl(string url)
            {
            }

            public void OpenFolder(string path)
            {
                OpenedFolders.Add(path);
            }

            public Task<bool> RegisterProtocolAsync(string scheme)
            {
                return Task.FromResult(false);
            }

            public bool TryMoveToRecycle(string path)
            {
                return false;
            }
        }

        [Fact]
        public async Task LoadManifestMarshalsUiUpdatesOntoUiThread()
        {
            const string json = "{\"versions\":[{\"id\":\"1.20.4\",\"type\":\"release\",\"url\":\"https://piston-meta.mojang.com/1.20.4.json\",\"releaseTime\":\"2023-12-07T00:00:00Z\"}]}";
            var http = new FakeHttpClient { MetadataDelayMilliseconds = 20 };
            http.Texts[BmclManifestUrl] = json;
            string gameDir = Path.Combine(_dir, "game-ui-thread");
            Directory.CreateDirectory(gameDir);
            using (var dispatcher = new StrictUiDispatcher())
            {
                var viewModel = new VersionsViewModel(
                    dispatcher,
                    new GameRepo(gameDir),
                    new VersionList(http, null, null),
                    new FakeInstallService(),
                    new FakeShellService(),
                    new FakeDialogService());
                EventHandler requireUi = (s, e) => dispatcher.VerifyAccess();
                viewModel.PropertyChanged += (s, e) => dispatcher.VerifyAccess();
                viewModel.RefreshManifestCommand.CanExecuteChanged += requireUi;
                viewModel.InstallCommand.CanExecuteChanged += requireUi;
                viewModel.StartInstallCommand.CanExecuteChanged += requireUi;

                await viewModel.LoadManifestAsync(false);

                Assert.False(viewModel.IsManifestFailed);
                Assert.False(viewModel.ShowManifestFailure);
                Assert.True(viewModel.HasGameVersions);
            }
        }

        [Fact]
        public async Task RefreshFailureDoesNotOverlayLoadedVersions()
        {
            const string json = "{\"versions\":[{\"id\":\"1.20.4\",\"type\":\"release\",\"url\":\"https://piston-meta.mojang.com/1.20.4.json\",\"releaseTime\":\"2023-12-07T00:00:00Z\"}]}";
            var http = new FakeHttpClient();
            http.Texts[BmclManifestUrl] = json;
            VersionsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeInstallService(), null, null, http, false);
            string toast = null;
            viewModel.ToastRequested = message => toast = message;

            await viewModel.LoadManifestAsync(false);
            Assert.True(viewModel.HasGameVersions);
            Assert.False(viewModel.ShowManifestFailure);

            http.Texts.Clear();
            await viewModel.LoadManifestAsync(true);

            Assert.True(viewModel.IsManifestFailed);
            Assert.True(viewModel.HasGameVersions);
            Assert.False(viewModel.ShowManifestFailure);
            Assert.False(string.IsNullOrEmpty(toast));
        }

        private sealed class StrictUiDispatcher : IUiDispatcher, IDisposable
        {
            private readonly object _gate = new object();
            private readonly System.Collections.Concurrent.BlockingCollection<Action> _queue =
                new System.Collections.Concurrent.BlockingCollection<Action>();
            private readonly Thread _thread;
            private bool _disposed;

            public StrictUiDispatcher()
            {
                _thread = new Thread(Run) { IsBackground = true };
                _thread.Start();
            }

            public bool IsUiThread
            {
                get { return Thread.CurrentThread.ManagedThreadId == _thread.ManagedThreadId; }
            }

            public void VerifyAccess()
            {
                if (!IsUiThread)
                {
                    throw new InvalidOperationException("Call from Invalid thread");
                }
            }

            public void Post(Action action)
            {
                lock (_gate)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    _queue.Add(action);
                }
            }

            public void Send(Action action)
            {
                if (IsUiThread)
                {
                    action();
                    return;
                }

                using (var done = new ManualResetEventSlim(false))
                {
                    Exception captured = null;
                    lock (_gate)
                    {
                        if (_disposed)
                        {
                            return;
                        }

                        _queue.Add(() =>
                        {
                            try
                            {
                                action();
                            }
                            catch (Exception ex)
                            {
                                captured = ex;
                            }
                            finally
                            {
                                done.Set();
                            }
                        });
                    }

                    done.Wait();
                    if (captured != null)
                    {
                        throw captured;
                    }
                }
            }

            public void Dispose()
            {
                lock (_gate)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    _disposed = true;
                    _queue.CompleteAdding();
                }

                _thread.Join(2000);
                _queue.Dispose();
            }

            private void Run()
            {
                foreach (Action action in _queue.GetConsumingEnumerable())
                {
                    action();
                }
            }
        }

        private sealed class FakeDialogService : IDialogService
        {
            public readonly List<Tuple<string, string>> Messages = new List<Tuple<string, string>>();
            public readonly List<Tuple<string, string>> Confirms = new List<Tuple<string, string>>();
            public bool ConfirmResult;

            public Task ShowMessageAsync(string title, string message)
            {
                Messages.Add(Tuple.Create(title, message));
                return Task.CompletedTask;
            }

            public Task<bool> ShowRetryAsync(string title, string message, string retryText)
            {
                return Task.FromResult(false);
            }

            public Task<bool> ShowConfirmAsync(string title, string message)
            {
                Confirms.Add(Tuple.Create(title, message));
                return Task.FromResult(ConfirmResult);
            }

            public Task ShowCrashAsync(CrashReport report)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class CountingTaskService : ITaskService
        {
            private readonly TaskService _inner;
            private int _subscribers;

            public CountingTaskService(TaskService inner)
            {
                _inner = inner;
            }

            public int SubscriberCount
            {
                get { return Volatile.Read(ref _subscribers); }
            }

            public event EventHandler Changed
            {
                add
                {
                    Interlocked.Increment(ref _subscribers);
                    _inner.Changed += value;
                }
                remove
                {
                    Interlocked.Decrement(ref _subscribers);
                    _inner.Changed -= value;
                }
            }

            public IReadOnlyList<TaskSnapshot> GetTasks() { return _inner.GetTasks(); }
            public IReadOnlyList<TaskSnapshot> GetActiveTasks() { return _inner.GetActiveTasks(); }
            public IReadOnlyList<TaskSnapshot> GetHistory() { return _inner.GetHistory(); }
            public string Start(string title, Func<TaskWorkContext, Task> work, string initialDetail = "", bool canPause = false)
            {
                return _inner.Start(title, work, initialDetail, canPause);
            }
            public bool Pause(string taskId) { return _inner.Pause(taskId); }
            public bool Resume(string taskId) { return _inner.Resume(taskId); }
            public bool Cancel(string taskId) { return _inner.Cancel(taskId); }
            public bool Retry(string taskId) { return _inner.Retry(taskId); }
            public int ClearEnded() { return _inner.ClearEnded(); }
        }
    }
}
