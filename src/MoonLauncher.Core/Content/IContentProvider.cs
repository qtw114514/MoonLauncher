using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Content
{
    // 搜索排序键；与 ViewModels 的 ContentSort 取值一致，provider 各自映射成源站参数
    public static class ContentSortOrder
    {
        public const string Relevance = "relevance";
        public const string Downloads = "downloads";
        public const string Updated = "updated";
        public const string Newest = "newest";
    }

    public sealed class ContentSearchPage
    {
        public List<SearchHit> Hits { get; set; }

        public bool HasMore { get; set; }

        public ContentSearchPage()
        {
            Hits = new List<SearchHit>();
        }
    }

    public interface IContentProvider
    {
        ContentSource Source { get; }

        Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, int offset, CancellationToken cancellationToken);

        Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, int offset, CancellationToken cancellationToken);

        // sort 取 ContentSortOrder 的值；null 或未知值按相关度处理
        Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken);

        Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken);

        Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, string category, int offset, CancellationToken cancellationToken);

        Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken);

        Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, CancellationToken cancellationToken);

        Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, VersionLoader loader, CancellationToken cancellationToken);
    }
}
