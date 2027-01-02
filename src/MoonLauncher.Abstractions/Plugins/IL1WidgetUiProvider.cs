using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class L1WidgetRenderSnapshot
    {
        public L1WidgetRenderSnapshot(
            WidgetContributionDefinition contribution,
            IList<WidgetNormalMapAsset> assets)
        {
            Contribution = contribution;
            Assets = assets ?? new List<WidgetNormalMapAsset>();
        }

        public WidgetContributionDefinition Contribution { get; private set; }

        public IList<WidgetNormalMapAsset> Assets { get; private set; }
    }

    public interface IL1WidgetUiProvider
    {
        Task<L1WidgetRenderSnapshot> RenderWidgetAsync(
            string pluginId,
            string widgetId,
            string stateJson,
            CancellationToken cancellationToken);

        Task<L1WidgetRenderSnapshot> DispatchWidgetEventAsync(
            string pluginId,
            string widgetId,
            string eventId,
            string payloadJson,
            string stateJson,
            CancellationToken cancellationToken);
    }
}
