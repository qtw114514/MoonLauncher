using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Content
{
    public sealed class ContentGameVersionFilterTests
    {
        [Fact]
        public async Task GameVersionsFilterIncludesAllAvailableVersionsFromProvider()
        {
            var providerVersions = new List<VersionEntry>
            {
                new VersionEntry { Id = "1.21.10", Type = "release" },
                new VersionEntry { Id = "1.20.4", Type = "release" },
                new VersionEntry { Id = "1.20.1", Type = "release" },
                new VersionEntry { Id = "23w13a", Type = "snapshot" },
                new VersionEntry { Id = "1.20.1", Type = "release" },
            };
            var vm = CreateViewModel(() => Task.FromResult(providerVersions));
            Assert.Equal(6, vm.GameVersions.Count);

            await vm.RefreshGameVersionsAsync();

            var values = vm.GameVersions.Select(option => option.Value).ToList();
            Assert.Equal(string.Empty, values[0]);
            Assert.Contains("1.21.10", values);
            Assert.Contains("1.20.4", values);
            Assert.Contains("1.20.1", values);
            Assert.Contains("23w13a", values);
            Assert.Contains("1.19.4", values);
            Assert.Equal(6, values.Count);
        }

        [Fact]
        public async Task GameVersionsFilterKeepsPreviousSelectionAndIncludesExtraInstalledVersions()
        {
            var installed = new List<string> { "1.20.1", "1.20.1-custom-forge" };
            var vm = CreateViewModel(() => Task.FromResult(new List<VersionEntry>
            {
                new VersionEntry { Id = "1.20.1", Type = "release" },
                new VersionEntry { Id = "1.21.4", Type = "release" },
            }), installed);
            await vm.RefreshGameVersionsAsync();
            vm.SelectedGameVersion = vm.GameVersions.First(o => o.Value == "1.20.1");

            await vm.RefreshGameVersionsAsync();

            Assert.Equal("1.20.1", vm.SelectedGameVersion.Value);
            Assert.Contains(vm.GameVersions, o => o.Value == "1.20.1-custom-forge");
        }

        [Fact]
        public async Task GameVersionsFilterFallsBackToInstalledWhenFetchFails()
        {
            var vm = CreateViewModel(() => Task.FromException<List<VersionEntry>>(new InvalidOperationException("offline")));
            await vm.RefreshGameVersionsAsync();
            Assert.Equal(3, vm.GameVersions.Count);
        }

        private static ContentViewModel CreateViewModel(Func<Task<List<VersionEntry>>> fetch, List<string> extraInstalled = null)
        {
            var targets = new List<ContentTarget>
            {
                new ContentTarget { Id = "v1", McVersion = "1.20.1" },
                new ContentTarget { Id = "v2", McVersion = "1.19.4" },
            };
            if (extraInstalled != null)
            {
                foreach (string version in extraInstalled)
                {
                    targets.Add(new ContentTarget { Id = "custom-" + version, McVersion = version });
                }
            }
            Func<CancellationToken, Task<List<VersionEntry>>> wrapped = _ => fetch();
            return new ContentViewModel(
                new InlineDispatcher(),
                new List<IContentProvider> { new StubProvider() },
                new StubTargets(targets),
                new StubInstaller(),
                new StubLocal(),
                new StubModpacks(),
                new StubMcmod(),
                new StubPicker(),
                new StubDialogs(),
                null, null, null, null, null, wrapped);
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread => true;
            public void Post(Action action) => action();
            public void Send(Action action) => action();
            public T Send<T>(Func<T> action) => action();
            public Task InvokeAsync(Action action) { action(); return Task.CompletedTask; }
        }

        private sealed class StubProvider : IContentProvider
        {
            public ContentSource Source => ContentSource.Modrinth;
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, int o, CancellationToken ct) => Task.FromResult(new List<SearchHit>());
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, VersionLoader l, int o, CancellationToken ct) => Task.FromResult(new List<SearchHit>());
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, int o, CancellationToken ct) => Task.FromResult(new List<SearchHit>());
            public Task<ContentSearchPage> SearchPageAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, int o, CancellationToken ct) => Task.FromResult(new ContentSearchPage());
            public Task<ContentSearchPage> SearchPageAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, string c, int o, CancellationToken ct) => Task.FromResult(new ContentSearchPage());
            public Task<ProjectDetails> GetDetailsAsync(string p, CancellationToken ct) => Task.FromResult(new ProjectDetails());
            public Task<List<ProjectFileEntry>> ListFilesAsync(string p, string v, CancellationToken ct) => Task.FromResult(new List<ProjectFileEntry>());
            public Task<List<ProjectFileEntry>> ListFilesAsync(string p, string v, VersionLoader l, CancellationToken ct) => Task.FromResult(new List<ProjectFileEntry>());
        }

        private sealed class StubTargets : IContentTargetService
        {
            private readonly List<ContentTarget> _targets;
            public StubTargets(List<ContentTarget> targets) { _targets = targets; }
            public List<ContentTarget> ListTargets() => _targets;
            public List<ContentWorld> ListWorlds(string versionId) => new List<ContentWorld>();
            public string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory) => string.Empty;
            public string GetWorldLevelName(string worldDirectoryPath) => string.Empty;
        }

        private sealed class StubInstaller : IContentInstaller
        {
            public Task<string> InstallAsync(ContentInstallRequest request, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null, IProgress<ContentDownloadProgress> detailedProgress = null) => Task.FromResult(string.Empty);
        }

        private sealed class StubLocal : IContentLocalService
        {
            public List<LocalModItem> Scan(string directory) => new List<LocalModItem>();
            public string SetEnabled(LocalModItem item, bool enabled) => item.FilePath;
            public void Delete(LocalModItem item) { }
        }

        private sealed class StubModpacks : IModpackService
        {
            public Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken) => Task.FromResult(new ImportedPack());
            public Task<ImportedPack> ImportAsNewInstanceAsync(string packPath, string preferredName, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null) => Task.FromResult(new ImportedPack());
            public Task<MrpackExportResult> ExportAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken) => Task.FromResult(new MrpackExportResult());
        }

        private sealed class StubMcmod : IMcmodIntroService
        {
            public Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken) => Task.FromResult(new McmodIntroText());
        }

        private sealed class StubPicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) => Task.FromResult<string>(null);
            public Task<string> PickFolderAsync() => Task.FromResult<string>(null);
            public Task<string> SaveFileAsync(string defaultName) => Task.FromResult<string>(null);
        }

        private sealed class StubDialogs : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) => Task.CompletedTask;
            public Task<bool> ShowConfirmAsync(string title, string message) => Task.FromResult(true);
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) => Task.FromResult(false);
            public Task ShowCrashAsync(MoonLauncher.Abstractions.Game.CrashReport report) => Task.CompletedTask;
        }
    }
}
