using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.Plugins.Packaging;

namespace MoonLauncher.Plugins.L0
{
    public sealed class WidgetManager : IWidgetManager, IWidgetPackageManager
    {
        private readonly string _installDirectory;
        private readonly Settings _settings;
        private readonly WidgetPackageStore _packages;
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
            string parent = Path.GetDirectoryName(_installDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            _packages = new WidgetPackageStore(parent ?? _installDirectory, settings);
        }

        public WidgetPackageStore Packages
        {
            get { return _packages; }
        }

        public event EventHandler Changed;

        public async Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                List<InstalledWidget> all = Snapshot();
                if (Directory.Exists(_packages.PackagesDirectory))
                {
                    foreach (string directory in Directory.GetDirectories(_packages.PackagesDirectory))
                    {
                        string pluginId = Path.GetFileName(directory);
                        MlpPackage package = null;
                        try
                        {
                            package = _packages.GetActive(pluginId);
                        }
                        catch (Exception ex)
                        {
                            Log.Warn("widget package skipped: " + pluginId + " (" + ex.Message + ")");
                        }

                        if (package == null)
                        {
                            continue;
                        }

                        var domains = new List<string>();
                        foreach (WidgetPermission permission in package.Kind == "l0" ? package.L0.Permissions : package.L1.Permissions)
                        {
                            domains.Add(permission.Domain);
                        }

                        if (package.Kind == "l0")
                        {
                            foreach (L0WidgetPrimitive widget in WidgetsOf(package.L0))
                            {
                                all.Add(new InstalledWidget(package.Id, widget.Id, package.Version, widget.Title,
                                    widget.Description, widget.Icon, IsPackageEnabled(package.Id, widget.Id), "l0", domains));
                            }
                        }
                        else
                        {
                            foreach (L0WidgetPrimitive widget in package.L1.Widgets)
                            {
                                all.Add(new InstalledWidget(package.Id, widget.Id, package.Version, widget.Title,
                                    widget.Description, widget.Icon, IsPackageEnabled(package.Id, widget.Id), "l1", domains));
                            }
                        }
                    }
                }

                all.Sort(CompareInstalled);
                return all;
            }
            finally
            {
                _gate.Release();
            }
        }

        public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken)
        {
            return InstallAsync(sourcePath, null, cancellationToken);
        }

        public async Task<WidgetInstallResult> InstallAsync(string sourcePath, IEnumerable<string> grantedDomains, CancellationToken cancellationToken)
        {
            if (sourcePath == null)
            {
                throw new ArgumentNullException("sourcePath");
            }

            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("widget plugin file was not found", sourcePath);
            }

            if (sourcePath.EndsWith(".mlp", StringComparison.OrdinalIgnoreCase))
            {
                return await InstallPackageAsync(sourcePath, grantedDomains, cancellationToken).ConfigureAwait(false);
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
                L0PluginManifest manifest;
                if (_plugins.TryGetValue(pluginId, out manifest))
                {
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
                else
                {
                    MlpPackage package = _packages.GetActive(pluginId);
                    if (package == null)
                    {
                        throw new KeyNotFoundException("widget plugin is not installed: " + pluginId);
                    }

                    snapshot = SetPackageEnabled(package, widgetId, enabled);
                    changed = true;
                }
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
                L0PluginManifest manifest;
                if (_plugins.TryGetValue(pluginId, out manifest))
                {
                    string target = Path.Combine(_installDirectory, manifest.Id + ".json");
                    if (File.Exists(target))
                    {
                        File.Delete(target);
                    }

                    foreach (L0WidgetPrimitive widget in WidgetsOf(manifest))
                    {
                        _settings.Remove(EnabledKey(manifest.Id, widget.Id));
                    }

                    _plugins.Remove(pluginId);
                }
                else if (_packages.GetActive(pluginId) != null)
                {
                    MlpPackage package = _packages.GetActive(pluginId);
                    IEnumerable<L0WidgetPrimitive> widgets = package.Kind == "l0"
                        ? WidgetsOf(package.L0)
                        : package.L1.Widgets;
                    foreach (L0WidgetPrimitive widget in widgets)
                    {
                        _settings.Remove(EnabledKey(pluginId, widget.Id));
                    }

                    _packages.Uninstall(pluginId);
                }
                else
                {
                    throw new KeyNotFoundException("widget plugin is not installed: " + pluginId);
                }

                _settings.SaveNow();
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
        }

        public async Task<string> InvokeL1Async(string pluginId, string widgetId, string method, string argumentsJson, CancellationToken cancellationToken)
        {
            MlpPackage package = _packages.GetActive(pluginId);
            if (package == null || package.Kind != "l1")
            {
                throw new KeyNotFoundException("installed L1 package was not found: " + pluginId);
            }

            var manifest = _packages.PrepareL1Load(pluginId, out string assemblyPath);
            var options = new L1.PluginHostOptions(L1.PluginHostOptions.ResolveDefaultHostPath());
            using (var process = new L1.L1PluginProcess(manifest, assemblyPath, options))
            {
                await process.StartAsync(cancellationToken).ConfigureAwait(false);
                var payload = JNode.CreateObject();
                payload["widgetId"] = JNode.CreateString(widgetId);
                payload["method"] = JNode.CreateString(method);
                payload["argumentsJson"] = JNode.CreateString(argumentsJson);
                string result = await process.InvokeAsync("widget.invoke", payload.Serialize(),
                    cancellationToken).ConfigureAwait(false);
                process.Stop();
                return result;
            }
        }

        private async Task<WidgetInstallResult> InstallPackageAsync(string sourcePath, IEnumerable<string> grantedDomains, CancellationToken cancellationToken)
        {
            WidgetInstallResult result;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                MlpPackage package = _packages.Install(sourcePath, grantedDomains);
                IEnumerable<L0WidgetPrimitive> widgets = package.Kind == "l0"
                    ? WidgetsOf(package.L0)
                    : package.L1.Widgets;
                var snapshots = new List<InstalledWidget>();
                foreach (L0WidgetPrimitive widget in widgets)
                {
                    _settings.Set(EnabledKey(package.Id, widget.Id), false);
                    snapshots.Add(new InstalledWidget(package.Id, widget.Id, package.Version, widget.Title,
                        widget.Description, widget.Icon, false, package.Kind));
                }

                _settings.SaveNow();
                result = new WidgetInstallResult(package.Id, package.Version, snapshots);
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
            return result;
        }

        private InstalledWidget SetPackageEnabled(MlpPackage package, string widgetId, bool enabled)
        {
            var domains = new List<string>();
            foreach (WidgetPermission permission in package.Kind == "l0" ? package.L0.Permissions : package.L1.Permissions)
            {
                domains.Add(permission.Domain);
            }

            foreach (L0WidgetPrimitive widget in package.Kind == "l0" ? WidgetsOf(package.L0) : package.L1.Widgets)
            {
                if (widget.Id == widgetId)
                {
                    _settings.Set(EnabledKey(package.Id, widgetId), enabled);
                    _settings.SaveNow();
                    return new InstalledWidget(package.Id, widget.Id, package.Version, widget.Title,
                        widget.Description, widget.Icon, enabled, package.Kind, domains);
                }
            }

            throw new KeyNotFoundException("widget was not found: " + widgetId);
        }

        private bool IsPackageEnabled(string pluginId, string widgetId)
        {
            return _settings.GetBool(EnabledKey(pluginId, widgetId), false);
        }

        private static int CompareInstalled(InstalledWidget left, InstalledWidget right)
        {
            int byPlugin = string.CompareOrdinal(left.PluginId, right.PluginId);
            return byPlugin != 0 ? byPlugin : string.CompareOrdinal(left.WidgetId, right.WidgetId);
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
