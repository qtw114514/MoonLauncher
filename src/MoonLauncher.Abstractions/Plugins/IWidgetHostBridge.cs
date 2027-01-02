using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class WidgetUiUpdatedEventArgs : EventArgs
    {
        public WidgetUiUpdatedEventArgs(
            string pluginId,
            string widgetId,
            WidgetContributionDefinition contribution,
            IList<WidgetNormalMapAsset> assets)
        {
            PluginId = pluginId;
            WidgetId = widgetId;
            Contribution = contribution;
            Assets = assets ?? new List<WidgetNormalMapAsset>();
        }

        public string PluginId { get; private set; }

        public string WidgetId { get; private set; }

        public WidgetContributionDefinition Contribution { get; private set; }

        public IList<WidgetNormalMapAsset> Assets { get; private set; }
    }

    public sealed class WidgetEffectUpdatedEventArgs : EventArgs
    {
        public WidgetEffectUpdatedEventArgs(
            string pluginId,
            string widgetId,
            WidgetEffectGraphDefinition effect,
            IList<WidgetNormalMapAsset> assets)
        {
            PluginId = pluginId;
            WidgetId = widgetId;
            Effect = effect;
            Assets = assets ?? new List<WidgetNormalMapAsset>();
        }

        public string PluginId { get; private set; }

        public string WidgetId { get; private set; }

        public WidgetEffectGraphDefinition Effect { get; private set; }

        public IList<WidgetNormalMapAsset> Assets { get; private set; }
    }

    public interface IWidgetHostBridge
    {
        event EventHandler<WidgetUiUpdatedEventArgs> WidgetUiUpdated;

        event EventHandler<WidgetEffectUpdatedEventArgs> WidgetEffectUpdated;

        event EventHandler ThemeOverrideChanged;

        string GetLauncherStateJson();

        Task<string> DispatchCommandAsync(string id);

        void ApplyThemeOverride(string pluginId, WidgetThemeOverrideDefinition themeOverride);

        void ClearThemeOverride(string pluginId);

        void NotifyWidgetUiUpdated(
            string pluginId,
            string widgetId,
            WidgetContributionDefinition contribution,
            IList<WidgetNormalMapAsset> assets);

        void NotifyWidgetEffectUpdated(
            string pluginId,
            string widgetId,
            WidgetEffectGraphDefinition effect,
            IList<WidgetNormalMapAsset> assets);
    }
}
