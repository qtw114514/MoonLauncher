using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Content
{
    public interface IContentProvider
    {
        ContentSource Source { get; }

        Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, int offset, CancellationToken cancellationToken);

        Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, int offset, CancellationToken cancellationToken);

        Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken);

        Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, CancellationToken cancellationToken);

        Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, VersionLoader loader, CancellationToken cancellationToken);
    }
}
