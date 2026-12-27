using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Content
{
    public sealed class IconConcurrencyBudgetTests
    {
        [Fact]
        public async Task RowIconPipelineLimitsConcurrentDecodesToFour()
        {
            var hits = new List<SearchHit>();
            for (int i = 0; i < 12; i++)
            {
                hits.Add(new SearchHit { Source = ContentSource.Modrinth, ProjectId = "p" + i, Name = "Mod" + i, IconUrl = "https://img.test/" + i + ".png" });
            }

            var http = new ConcurrencyFakeHttp();
            var decoder = new ConcurrencyTrackingDecoder();
            var provider = new ConcurrencySingleProvider(hits);
            var vm = new ContentViewModel(
                new ConcurrencyInlineDispatcher(),
                new IContentProvider[] { provider },
                new ConcurrencyTargetService(),
                new ConcurrencyInstaller(),
                new ConcurrencyLocalService(),
                new ConcurrencyModpackService(),
                new ConcurrencyMcmodService(),
                new ConcurrencyFilePicker(),
                new ConcurrencyDialogs(),
                null,
                new ConcurrencyTranslator(),
                null,
                new ContentIconService(http),
                decoder);

            await vm.SearchAsync();
            for (int i = 0; i < 400 && decoder.MaxActive <= 4 || !AllIconsLoaded(vm); i++)
            {
                await Task.Delay(20);
            }

            Assert.True(AllIconsLoaded(vm));
            Assert.True(decoder.MaxActive <= 4, "Expected max concurrent decodes <= 4 but saw " + decoder.MaxActive);
        }

        private static bool AllIconsLoaded(ContentViewModel vm)
        {
            if (vm.Results.Count != 12) return false;
            for (int i = 0; i < vm.Results.Count; i++) if (!vm.Results[i].HasIcon) return false;
            return true;
        }

        private sealed class ConcurrencyTrackingDecoder : IImageDecoder
        {
            private int _active;
            public int MaxActive { get; private set; }

            public async Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                int now = Interlocked.Increment(ref _active);
                if (now > MaxActive) MaxActive = now;
                try
                {
                    await Task.Delay(25);
                    return source;
                }
                finally
                {
                    Interlocked.Decrement(ref _active);
                }
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex) { return Task.FromResult(source); }
        }

        private sealed class ConcurrencyFakeHttp : IHttpClient
        {
            public Task<byte[]> GetBytesAsync(string url) { return Task.FromResult(new byte[] { 1, 2, 3 }); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken ct) { return Task.FromResult(new byte[] { 1, 2, 3 }); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, CancellationToken ct) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken ct) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken ct) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken ct) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Http.RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken ct) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers, CancellationToken ct) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken ct) { throw new NotSupportedException(); }
        }

        private sealed class ConcurrencySingleProvider : IContentProvider
        {
            private readonly List<SearchHit> _hits;
            public ConcurrencySingleProvider(List<SearchHit> hits) { _hits = hits; }
            public ContentSource Source { get { return ContentSource.Modrinth; } }
            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, int offset, CancellationToken ct) { return Task.FromResult(_hits); }
            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, int offset, CancellationToken ct) { return Task.FromResult(_hits); }
            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken ct) { return Task.FromResult(_hits); }
            public Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken ct) { return SearchPageAsync(query, mcVersion, type, loader, sort, null, offset, ct); }
            public Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, string category, int offset, CancellationToken ct)
            {
                return Task.FromResult(new ContentSearchPage { Hits = _hits, HasMore = false });
            }
            public Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken) { return Task.FromResult(new ProjectDetails()); }
            public Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, CancellationToken cancellationToken) { return Task.FromResult(new List<ProjectFileEntry>()); }
            public Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, VersionLoader loader, CancellationToken cancellationToken) { return Task.FromResult(new List<ProjectFileEntry>()); }
        }

        private sealed class ConcurrencyInlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class ConcurrencyTranslator : IContentQueryTranslator
        {
            public string Translate(string query) { return query; }
        }

        private sealed class ConcurrencyTargetService : IContentTargetService
        {
            public List<ContentTarget> ListTargets() { return new List<ContentTarget>(); }
            public List<ContentWorld> ListWorlds(string versionId) { return new List<ContentWorld>(); }
            public string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory) { return string.Empty; }
            public string GetWorldLevelName(string worldDirectoryPath) { return string.Empty; }
        }

        private sealed class ConcurrencyInstaller : IContentInstaller
        {
            public Task<string> InstallAsync(ContentInstallRequest request, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null, IProgress<ContentDownloadProgress> detailedProgress = null) { return Task.FromResult(string.Empty); }
        }

        private sealed class ConcurrencyLocalService : IContentLocalService
        {
            public List<LocalModItem> Scan(string directory) { return new List<LocalModItem>(); }
            public string SetEnabled(LocalModItem item, bool enabled) { return string.Empty; }
            public void Delete(LocalModItem item) { }
        }

        private sealed class ConcurrencyModpackService : IModpackService
        {
            public Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken) { return Task.FromResult<ImportedPack>(null); }
            public Task<ImportedPack> ImportAsNewInstanceAsync(string packPath, string preferredName, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null) { return Task.FromResult<ImportedPack>(null); }
            public Task<MrpackExportResult> ExportAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken) { return Task.FromResult<MrpackExportResult>(null); }
        }

        private sealed class ConcurrencyMcmodService : IMcmodIntroService
        {
            public Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken) { return Task.FromResult<McmodIntroText>(null); }
        }

        private sealed class ConcurrencyFilePicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult<string>(null); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult<string>(null); }
        }

        private sealed class ConcurrencyDialogs : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }
            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(false); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }
    }
}
