using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Content
{
    public sealed class ContentDeduplicateTests
    {
        [Fact]
        public void SourceOrderFollowsPclAndDefaultSourceIsModrinth()
        {
            var mr = new DedupFakeProvider(ContentSource.Modrinth);
            var cf = new DedupFakeProvider(ContentSource.CurseForge);
            ContentViewModel vm = CreateViewModel(mr, cf);

            Assert.Equal(new[] { "", "curseforge", "modrinth" }, new[] { vm.Sources[0].Value, vm.Sources[1].Value, vm.Sources[2].Value });
            Assert.Equal("modrinth", vm.SelectedSource.Value);
        }

        [Fact]
        public async Task DefaultSourceSearchesModrinthOnlyUntilAllSourcesSelected()
        {
            var mr = new DedupFakeProvider(ContentSource.Modrinth);
            var cf = new DedupFakeProvider(ContentSource.CurseForge);
            mr.Pages[0] = Page(0, false, Hit(ContentSource.Modrinth, "mr-only", "Sodium", 10));
            cf.Pages[0] = Page(0, false, Hit(ContentSource.CurseForge, "cf-only", "Sodium", 20));
            ContentViewModel vm = CreateViewModel(mr, cf);

            await vm.SearchAsync();

            Assert.NotEmpty(mr.Offsets);
            Assert.Empty(cf.Offsets);

            mr.Offsets.Clear();
            vm.SelectedSource = vm.Sources[0];
            mr.Offsets.Clear();
            cf.Offsets.Clear();
            await vm.SearchAsync();

            Assert.NotEmpty(mr.Offsets);
            Assert.NotEmpty(cf.Offsets);
        }

        [Fact]
        public async Task CrossSourceSameNameKeepsSingleHigherDownloadsCard()
        {
            var mr = new DedupFakeProvider(ContentSource.Modrinth);
            var cf = new DedupFakeProvider(ContentSource.CurseForge);
            mr.Pages[0] = Page(0, false, Hit(ContentSource.Modrinth, "mr-sodium", "Sodium", 100));
            cf.Pages[0] = Page(0, false, Hit(ContentSource.CurseForge, "cf-sodium", "  sodium ", 500));
            ContentViewModel vm = CreateViewModel(mr, cf);
            vm.SelectedSource = vm.Sources[0];
            mr.Offsets.Clear();
            cf.Offsets.Clear();

            await vm.SearchAsync();

            SearchResultRow only = Assert.Single(vm.Results);
            Assert.Equal("cf-sodium", only.ProjectId);
        }

        [Fact]
        public async Task DistinctNamesAcrossSourcesBothRemainVisible()
        {
            var mr = new DedupFakeProvider(ContentSource.Modrinth);
            var cf = new DedupFakeProvider(ContentSource.CurseForge);
            mr.Pages[0] = Page(0, false, Hit(ContentSource.Modrinth, "mr", "Sodium", 10));
            cf.Pages[0] = Page(0, false, Hit(ContentSource.CurseForge, "cf", "Sodium CF", 20));
            ContentViewModel vm = CreateViewModel(mr, cf);
            vm.SelectedSource = vm.Sources[0];
            mr.Offsets.Clear();
            cf.Offsets.Clear();

            await vm.SearchAsync();

            Assert.Equal(2, vm.Results.Count);
        }

        [Fact]
        public async Task LoadMoreDoesNotReintroduceCrossSourceDuplicateName()
        {
            var mr = new DedupFakeProvider(ContentSource.Modrinth);
            var cf = new DedupFakeProvider(ContentSource.CurseForge);
            mr.Pages[0] = Page(0, true, Hit(ContentSource.Modrinth, "mr-sodium", "Sodium", 100), Hit(ContentSource.Modrinth, "mr-lithium", "Lithium", 80));
            cf.Pages[0] = Page(0, true, Hit(ContentSource.CurseForge, "cf-sodium", "Sodium", 90));
            mr.Pages[50] = Page(50, false, Hit(ContentSource.Modrinth, "mr-iron", "Iron", 50));
            cf.Pages[50] = Page(50, false, Hit(ContentSource.CurseForge, "cf-lithium2", " lithium ", 60));
            ContentViewModel vm = CreateViewModel(mr, cf);
            vm.SelectedSource = vm.Sources[0];
            mr.Offsets.Clear();
            cf.Offsets.Clear();

            await vm.SearchAsync();
            Assert.Equal(2, vm.Results.Count);
            Assert.True(vm.CanLoadMore);

            await vm.RequestMoreAsync();

            Assert.Equal(3, vm.Results.Count);
            Assert.Contains(vm.Results, r => r.ProjectId == "mr-iron");
            Assert.DoesNotContain(vm.Results, r => r.ProjectId == "cf-lithium2");
            Assert.DoesNotContain(vm.Results, r => r.ProjectId == "cf-sodium");
        }

        private static SearchHit Hit(ContentSource source, string id, string name, long downloads)
        {
            return new SearchHit
            {
                Source = source,
                ProjectId = id,
                Name = name,
                Downloads = downloads
            };
        }

        private static ContentSearchPage Page(int offset, bool hasMore, params SearchHit[] hits)
        {
            return new ContentSearchPage { Hits = new List<SearchHit>(hits), HasMore = hasMore };
        }

        private static ContentViewModel CreateViewModel(params IContentProvider[] providers)
        {
            return new ContentViewModel(
                new DedupInlineDispatcher(),
                providers,
                new DedupTargetService(),
                new DedupInstaller(),
                new DedupLocalService(),
                new DedupModpackService(),
                new DedupMcmodService(),
                new DedupFilePicker(),
                new DedupDialogs(),
                null,
                new DedupTranslator(),
                null,
                null,
                null);
        }

        private sealed class DedupInlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class DedupTranslator : IContentQueryTranslator
        {
            public string Translate(string query) { return query; }
        }

        private sealed class DedupTargetService : IContentTargetService
        {
            public List<ContentTarget> ListTargets() { return new List<ContentTarget>(); }
            public List<ContentWorld> ListWorlds(string versionId) { return new List<ContentWorld>(); }
            public string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory) { return string.Empty; }
            public string GetWorldLevelName(string worldDirectoryPath) { return string.Empty; }
        }

        private sealed class DedupInstaller : IContentInstaller
        {
            public Task<string> InstallAsync(ContentInstallRequest request, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null, IProgress<ContentDownloadProgress> detailedProgress = null)
            {
                return Task.FromResult(string.Empty);
            }
        }

        private sealed class DedupLocalService : IContentLocalService
        {
            public List<LocalModItem> Scan(string directory) { return new List<LocalModItem>(); }
            public string SetEnabled(LocalModItem item, bool enabled) { return string.Empty; }
            public void Delete(LocalModItem item) { }
        }

        private sealed class DedupModpackService : IModpackService
        {
            public Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken) { return Task.FromResult<ImportedPack>(null); }
            public Task<ImportedPack> ImportAsNewInstanceAsync(string packPath, string preferredName, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null) { return Task.FromResult<ImportedPack>(null); }
            public Task<MrpackExportResult> ExportAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken) { return Task.FromResult<MrpackExportResult>(null); }
        }

        private sealed class DedupMcmodService : IMcmodIntroService
        {
            public Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken) { return Task.FromResult<McmodIntroText>(null); }
        }

        private sealed class DedupFilePicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult<string>(null); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult<string>(null); }
        }

        private sealed class DedupDialogs : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }
            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(false); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class DedupFakeProvider : IContentProvider
        {
            public DedupFakeProvider(ContentSource source)
            {
                Source = source;
                Pages = new Dictionary<int, ContentSearchPage>();
                Offsets = new List<int>();
            }

            public ContentSource Source { get; private set; }
            public Dictionary<int, ContentSearchPage> Pages { get; private set; }
            public List<int> Offsets { get; private set; }

            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, int offset, CancellationToken cancellationToken)
            {
                return SearchAsync(query, mcVersion, type, VersionLoader.Vanilla, offset, cancellationToken);
            }

            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, int offset, CancellationToken cancellationToken)
            {
                return SearchAsync(query, mcVersion, type, loader, null, offset, cancellationToken);
            }

            public async Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken)
            {
                ContentSearchPage page = await SearchPageAsync(query, mcVersion, type, loader, sort, offset, cancellationToken);
                return page.Hits;
            }

            public Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken)
            {
                return SearchPageAsync(query, mcVersion, type, loader, sort, null, offset, cancellationToken);
            }

            public Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, string category, int offset, CancellationToken cancellationToken)
            {
                Offsets.Add(offset);
                ContentSearchPage page;
                if (!Pages.TryGetValue(offset, out page))
                {
                    page = new ContentSearchPage { HasMore = false };
                }
                return Task.FromResult(page);
            }

            public Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken)
            {
                return Task.FromResult(new ProjectDetails());
            }

            public Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, CancellationToken cancellationToken)
            {
                return ListFilesAsync(projectId, mcVersion, VersionLoader.Vanilla, cancellationToken);
            }

            public Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, VersionLoader loader, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<ProjectFileEntry>());
            }
        }
    }
}
