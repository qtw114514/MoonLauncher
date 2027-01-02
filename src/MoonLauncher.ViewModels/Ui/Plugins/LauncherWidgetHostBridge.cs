using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;

namespace MoonLauncher.ViewModels.Ui.Plugins
{
    public sealed class LauncherWidgetHostBridge : IWidgetHostBridge
    {
        private readonly IWidgetCommandDispatcher _commands;
        private readonly Func<string> _stateProvider;

        public LauncherWidgetHostBridge(
            IWidgetCommandDispatcher commands,
            Func<string> stateProvider)
        {
            _commands = commands;
            _stateProvider = stateProvider;
        }

        public event EventHandler<WidgetUiUpdatedEventArgs> WidgetUiUpdated;

        public event EventHandler<WidgetEffectUpdatedEventArgs> WidgetEffectUpdated;

        public event EventHandler ThemeOverrideChanged;

        public string GetLauncherStateJson()
        {
            return _stateProvider == null ? "{}" : (_stateProvider() ?? "{}");
        }

        public static string BuildLauncherStateJson(
            string platform,
            string theme,
            string accent,
            string language,
            string page,
            string selectedVersion,
            int versionCount,
            string accountName,
            string accountType,
            bool isLaunching)
        {
            var node = JNode.CreateObject();
            node["platform"] = JNode.CreateString(platform ?? string.Empty);
            node["theme"] = JNode.CreateString(theme ?? string.Empty);
            node["accent"] = JNode.CreateString(accent ?? string.Empty);
            node["language"] = JNode.CreateString(language ?? string.Empty);
            node["page"] = JNode.CreateString(page ?? string.Empty);
            node["selectedVersion"] = JNode.CreateString(selectedVersion ?? string.Empty);
            node["versionCount"] = JNode.CreateNumber(versionCount);
            node["accountName"] = JNode.CreateString(accountName ?? string.Empty);
            node["accountType"] = JNode.CreateString(accountType ?? string.Empty);
            node["isLaunching"] = JNode.CreateBool(isLaunching);
            return node.Serialize();
        }

        public async Task<string> DispatchCommandAsync(string id)
        {
            if (_commands == null)
            {
                throw new InvalidOperationException("command dispatcher is not available");
            }

            await _commands.DispatchAsync(id).ConfigureAwait(false);
            var response = JNode.CreateObject();
            response["ok"] = JNode.CreateBool(true);
            response["id"] = JNode.CreateString(id);
            return response.Serialize();
        }

        public void ApplyThemeOverride(string pluginId, WidgetThemeOverrideDefinition themeOverride)
        {
            if (themeOverride == null)
            {
                ClearThemeOverride(pluginId);
                return;
            }

            bool applied = ThemeTokens.ApplyPluginThemeOverride(
                pluginId,
                themeOverride.Accent,
                themeOverride.CornerRadiusWidget,
                themeOverride.Material,
                themeOverride.Colors);
            if (applied)
            {
                EventHandler handler = ThemeOverrideChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        public void ClearThemeOverride(string pluginId)
        {
            if (ThemeTokens.ClearPluginThemeOverride(pluginId))
            {
                EventHandler handler = ThemeOverrideChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        public void NotifyWidgetUiUpdated(
            string pluginId,
            string widgetId,
            WidgetContributionDefinition contribution,
            IList<WidgetNormalMapAsset> assets)
        {
            EventHandler<WidgetUiUpdatedEventArgs> handler = WidgetUiUpdated;
            if (handler != null)
            {
                handler(this, new WidgetUiUpdatedEventArgs(pluginId, widgetId, contribution, assets));
            }
        }

        public void NotifyWidgetEffectUpdated(
            string pluginId,
            string widgetId,
            WidgetEffectGraphDefinition effect,
            IList<WidgetNormalMapAsset> assets)
        {
            EventHandler<WidgetEffectUpdatedEventArgs> handler = WidgetEffectUpdated;
            if (handler != null)
            {
                handler(this, new WidgetEffectUpdatedEventArgs(pluginId, widgetId, effect, assets));
            }
        }
    }
}
