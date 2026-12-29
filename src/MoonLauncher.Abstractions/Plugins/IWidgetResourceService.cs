using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public interface IWidgetResourceService
    {
        Task<WidgetFetchResult> FetchJsonAsync(
            string url,
            IDictionary<string, string> scalarExtract,
            IDictionary<string, WidgetListExtractDefinition> listExtract,
            IList<string> allowedHosts,
            int cacheSeconds,
            bool bypassCache,
            CancellationToken cancellationToken);

        Task<WidgetFetchResult> FetchTextAsync(
            string url,
            IDictionary<string, WidgetRegexExtractDefinition> regexExtract,
            IList<string> allowedHosts,
            int cacheSeconds,
            bool bypassCache,
            CancellationToken cancellationToken);

        Task<byte[]> FetchImageAsync(
            string url,
            IList<string> allowedHosts,
            int cacheSeconds,
            bool bypassCache,
            CancellationToken cancellationToken);
    }
}
