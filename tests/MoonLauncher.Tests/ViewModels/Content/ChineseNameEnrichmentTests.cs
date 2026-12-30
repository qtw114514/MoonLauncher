using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Content
{
    public sealed class ChineseNameEnrichmentTests
    {
        [Theory]
        [InlineData("机械动力 (Create)", "机械动力")]
        [InlineData("Create (机械动力)", "机械动力")]
        [InlineData("更好的末地 - BetterEnd", "更好的末地")]
        [InlineData("热力系列：扩展 (Thermal Expansion)", "热力系列：扩展")]
        [InlineData("Fabric API", null)]
        [InlineData("", null)]
        public void ExtractChineseTitleHandlesCommonMcmodFormats(string title, string expected)
        {
            Assert.Equal(expected, McmodIntro.ExtractChineseTitle(title));
        }

        [Fact]
        public void SetChineseNameAppendsParenthesesAndSkipsDuplicates()
        {
            var row = new SearchResultRow(new SearchHit { Name = "Create" });
            row.SetChineseName("机械动力");
            Assert.Equal("Create（机械动力）", row.Name);

            var alreadyChinese = new SearchResultRow(new SearchHit { Name = "机械动力" });
            alreadyChinese.SetChineseName("机械动力");
            Assert.Equal("机械动力", alreadyChinese.Name);
        }

        [Fact]
        public async Task SearchResultsAreEnrichedWithChineseNamesAndCached()
        {
            int lookupCount = 0;
            Func<string, CancellationToken, Task<string>> provider = (name, ct) =>
            {
                Interlocked.Increment(ref lookupCount);
                return Task.FromResult(name == "Create" ? "机械动力" : null);
            };
            var hits = new List<SearchHit>
            {
                new SearchHit { Source = ContentSource.Modrinth, ProjectId = "p1", Name = "Create" },
                new SearchHit { Source = ContentSource.Modrinth, ProjectId = "p2", Name = "UntranslatedMod" },
            };
            var vm = new ContentViewModel(
                new InlineDispatcher(),
                new List<IContentProvider> { new FixedProvider(hits) },
                new StubTargets(),
                new StubInstaller(),
                new StubLocal(),
                new StubModpacks(),
                new StubMcmod(),
                new StubPicker(),
                new StubDialogs(),
                null, null, null, null, null, null, provider);
            vm.SearchText = "create";

            await vm.SearchAsync();
            await WaitUntilAsync(() => vm.Results.Count == 2 && vm.Results[0].Name == "Create（机械动力）");

            Assert.Equal("Create（机械动力）", vm.Results[0].Name);
            Assert.Equal("UntranslatedMod", vm.Results[1].Name);
            int callsAfterFirst = lookupCount;
            await vm.RefreshGameVersionsAsync();
            await Task.Delay(200);
            Assert.Equal(callsAfterFirst, lookupCount);
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                if (condition()) return;
                await Task.Delay(30);
            }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread => true;
            public void Post(Action action) => action();
            public void Send(Action action) => action();
            public T Send<T>(Func<T> action) => action();
            public Task InvokeAsync(Action action) { action(); return Task.CompletedTask; }
        }

        private sealed class FixedProvider : IContentProvider
        {
            private readonly List<SearchHit> _hits;
            public FixedProvider(List<SearchHit> hits) { _hits = hits; }
            public ContentSource Source => ContentSource.Modrinth;
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, int o, CancellationToken ct) => Task.FromResult(_hits);
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, VersionLoader l, int o, CancellationToken ct) => Task.FromResult(_hits);
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, int o, CancellationToken ct) => Task.FromResult(_hits);
            public Task<ContentSearchPage> SearchPageAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, int o, CancellationToken ct) => Task.FromResult(new ContentSearchPage { Hits = _hits });
            public Task<ContentSearchPage> SearchPageAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, string c, int o, CancellationToken ct) => Task.FromResult(new ContentSearchPage { Hits = _hits });
            public Task<ProjectDetails> GetDetailsAsync(string p, CancellationToken ct) => Task.FromResult(new ProjectDetails());
            public Task<List<ProjectFileEntry>> ListFilesAsync(string p, string v, CancellationToken ct) => Task.FromResult(new List<ProjectFileEntry>());
            public Task<List<ProjectFileEntry>> ListFilesAsync(string p, string v, VersionLoader l, CancellationToken ct) => Task.FromResult(new List<ProjectFileEntry>());
        }

        private sealed class StubTargets : IContentTargetService
        {
            public List<ContentTarget> ListTargets() => new List<ContentTarget> { new ContentTarget { Id = "t", McVersion = "1.20.1" } };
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
            public string SetEnabled(LocalModItem item, bool enabled) => string.Empty;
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
            public Task ShowCrashAsync(CrashReport report) => Task.CompletedTask;
        }
    }
}
