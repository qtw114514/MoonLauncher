using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.L0
{
    public sealed class WidgetManager : IWidgetManager
    {
        private readonly string _installDirectory;
        private readonly Settings _settings;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, L0PluginManifest> _plugins = new Dictionary<string, L0PluginManifest>(StringComparer.Ordinal);
        private bool _loaded;

        public WidgetManager(string installDirectory, Settings settings)
        {
            if (string.IsNullOrEmpty(installDirectory))
            {
                throw new ArgumentNullException("installDirectory");
            }

            _installDirectory = installDirectory;
            _settings = settings ?? throw new ArgumentNullException("settings");
        }

        public event EventHandler Changed;

        public async Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                return Snapshot();
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken)
        {
            if (sourcePath == null)
            {
                throw new ArgumentNullException("sourcePath");
            }

            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("widget plugin file was not found", sourcePath);
            }

            WidgetInstallResult result;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                cancellationToken.ThrowIfCancellationRequested();

                if (new FileInfo(sourcePath).Length > ManifestJson.MaximumBytes)
                {
                    throw new PluginManifestException("manifest exceeds 1 MiB");
                }

                string json = File.ReadAllText(sourcePath);
                L0PluginManifest manifest = L0ManifestParser.Parse(json);
                List<L0WidgetPrimitive> widgets = WidgetsOf(manifest);
                if (widgets.Count == 0)
                {
                    throw new PluginManifestException("manifest contains no widget primitive");
                }

                if (_plugins.ContainsKey(manifest.Id))
                {
                    throw new InvalidOperationException("widget plugin is already installed: " + manifest.Id);
                }

                Directory.CreateDirectory(_installDirectory);
                string target = Path.Combine(_installDirectory, manifest.Id + ".json");
                string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, json);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (File.Exists(target))
                    {
                        File.Delete(target);
                    }

                    File.Move(temp, target);
                }
                catch
                {
                    TryDelete(temp);
                    throw;
                }

                _plugins.Add(manifest.Id, manifest);
                foreach (L0WidgetPrimitive widget in widgets)
                {
                    _settings.Set(EnabledKey(manifest.Id, widget.Id), false);
                }

                _settings.SaveNow();
                result = new WidgetInstallResult(manifest.Id, manifest.Version, SnapshotsOf(manifest));
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
            return result;
        }

        public async Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken)
        {
            if (pluginId == null)
            {
                throw new ArgumentNullException("pluginId");
            }

            if (widgetId == null)
            {
                throw new ArgumentNullException("widgetId");
            }

            InstalledWidget snapshot;
            bool changed = false;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                L0PluginManifest manifest = FindPlugin(pluginId);
                L0WidgetPrimitive widget = FindWidget(manifest, widgetId);
                string key = EnabledKey(pluginId, widgetId);
                if (_settings.GetBool(key, false) != enabled)
                {
                    _settings.Set(key, enabled);
                    _settings.SaveNow();
                    changed = true;
                }

                snapshot = SnapshotOf(manifest, widget);
            }
            finally
            {
                _gate.Release();
            }

            if (changed)
            {
                RaiseChanged();
            }

            return snapshot;
        }

        public async Task UninstallAsync(string pluginId, CancellationToken cancellationToken)
        {
            if (pluginId == null)
            {
                throw new ArgumentNullException("pluginId");
            }

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                L0PluginManifest manifest = FindPlugin(pluginId);
                string target = Path.Combine(_installDirectory, manifest.Id + ".json");
                if (File.Exists(target))
                {
                    File.Delete(target);
                }

                foreach (L0WidgetPrimitive widget in WidgetsOf(manifest))
                {
                    _settings.Remove(EnabledKey(manifest.Id, widget.Id));
                }

                _settings.SaveNow();
                _plugins.Remove(manifest.Id);
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
        }

        private void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            if (!Directory.Exists(_installDirectory))
            {
                return;
            }

            foreach (string path in Directory.GetFiles(_installDirectory, "*.json"))
            {
                try
                {
                    L0PluginManifest manifest = L0ManifestParser.Parse(File.ReadAllText(path));
                    if (WidgetsOf(manifest).Count == 0 || _plugins.ContainsKey(manifest.Id))
                    {
                        Log.Warn("widget plugin file skipped: " + path);
                        continue;
                    }

                    _plugins.Add(manifest.Id, manifest);
                }
                catch (Exception ex)
                {
                    Log.Warn("widget plugin file failed to load: " + path + " (" + ex.Message + ")");
                }
            }
        }

        private static List<L0WidgetPrimitive> WidgetsOf(L0PluginManifest manifest)
        {
            var widgets = new List<L0WidgetPrimitive>();
            foreach (L0Primitive primitive in manifest.Primitives)
            {
                L0WidgetPrimitive widget = primitive as L0WidgetPrimitive;
                if (widget != null)
                {
                    widgets.Add(widget);
                }
            }

            widgets.Sort(CompareWidgets);
            return widgets;
        }

        private L0PluginManifest FindPlugin(string pluginId)
        {
            L0PluginManifest manifest;
            if (!_plugins.TryGetValue(pluginId, out manifest))
            {
                throw new KeyNotFoundException("widget plugin is not installed: " + pluginId);
            }

            return manifest;
        }

        private static L0WidgetPrimitive FindWidget(L0PluginManifest manifest, string widgetId)
        {
            foreach (L0WidgetPrimitive widget in WidgetsOf(manifest))
            {
                if (widget.Id == widgetId)
                {
                    return widget;
                }
            }

            throw new KeyNotFoundException("widget was not found: " + widgetId);
        }

        private List<InstalledWidget> Snapshot()
        {
            var pluginIds = new List<string>(_plugins.Keys);
            pluginIds.Sort(StringComparer.Ordinal);
            var list = new List<InstalledWidget>();
            foreach (string pluginId in pluginIds)
            {
                list.AddRange(SnapshotsOf(_plugins[pluginId]));
            }

            return list;
        }

        private List<InstalledWidget> SnapshotsOf(L0PluginManifest manifest)
        {
            var list = new List<InstalledWidget>();
            foreach (L0WidgetPrimitive widget in WidgetsOf(manifest))
            {
                list.Add(SnapshotOf(manifest, widget));
            }

            return list;
        }

        private InstalledWidget SnapshotOf(L0PluginManifest manifest, L0WidgetPrimitive widget)
        {
            return new InstalledWidget(
                manifest.Id,
                widget.Id,
                manifest.Version,
                widget.Title,
                widget.Description,
                widget.Icon,
                _settings.GetBool(EnabledKey(manifest.Id, widget.Id), false));
        }

        private static string EnabledKey(string pluginId, string widgetId)
        {
            return "plugins." + pluginId + ".widgets." + widgetId + ".enabled";
        }

        private static int CompareWidgets(L0WidgetPrimitive left, L0WidgetPrimitive right)
        {
            return string.CompareOrdinal(left.Id, right.Id);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
        }

        private void RaiseChanged()
        {
            EventHandler handler = Changed;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
