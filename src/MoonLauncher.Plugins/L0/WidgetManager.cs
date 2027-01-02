using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.Plugins.Packaging;

namespace MoonLauncher.Plugins.L0
{
    public sealed class WidgetManager : IWidgetManager, IWidgetPackageManager, IL1WidgetUiProvider, IDisposable
    {
        private const int ReloadDebounceMilliseconds = 300;
        private const int ReloadRetryCount = 3;
        private const int ReloadRetryDelayMilliseconds = 100;

        private readonly string _installDirectory;
        private readonly Settings _settings;
        private readonly WidgetPackageStore _packages;
        private readonly string _hostVersion;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, L0PluginManifest> _plugins = new Dictionary<string, L0PluginManifest>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlainTextRegistration> _declarative = new Dictionary<string, PlainTextRegistration>(StringComparer.Ordinal);
        private readonly object _reloadSync = new object();
        private readonly HashSet<string> _watchedSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _pendingReloads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FileSystemWatcher> _watchers = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        private readonly object _l1SessionsLock = new object();
        private readonly Dictionary<string, L1WidgetSession> _l1Sessions = new Dictionary<string, L1WidgetSession>(StringComparer.Ordinal);
        private Timer _reloadTimer;
        private bool _loaded;
        private bool _disposed;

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
            Version assemblyVersion = typeof(WidgetManager).Assembly.GetName().Version;
            _hostVersion = assemblyVersion == null ? "0.0.0" : assemblyVersion.ToString(3);
            L.Changed += OnLocalizationChanged;
        }

        public WidgetPackageStore Packages
        {
            get { return _packages; }
        }

        public IWidgetHostBridge HostBridge { get; set; }

        public event EventHandler Changed;

        public async Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                List<InstalledWidget> all = Snapshot();
                foreach (PlainTextRegistration registration in _declarative.Values)
                {
                    all.AddRange(SnapshotsOfPlainText(registration));
                }

                if (Directory.Exists(_packages.PackagesDirectory))
                {
                    foreach (string directory in Directory.GetDirectories(_packages.PackagesDirectory))
                    {
                        string pluginId = Path.GetFileName(directory);
                        if (_declarative.ContainsKey(pluginId))
                        {
                            continue;
                        }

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

                        IList<string> granted = new List<string>(_packages.GrantedDomains(package.Id, package.Version));
                        if (package.Kind == "l0")
                        {
                            foreach (L0WidgetPrimitive widget in WidgetsOf(package.L0))
                            {
                                all.Add(new InstalledWidget(
                                    package.Id,
                                    widget.Id,
                                    package.Version,
                                    Localize(package.L0, widget.Title),
                                    Localize(package.L0, widget.Description),
                                    widget.Icon,
                                    IsEnabled(package.Id, widget.Id, false),
                                    "l0",
                                    granted,
                                    WidgetContributionSnapshot.Copy(widget.Contribution, value => Localize(package.L0, value)),
                                    package.L0.Author,
                                    package.L0.MinHostVersion));
                            }
                        }
                        else
                        {
                            foreach (L0WidgetPrimitive widget in package.L1.Widgets)
                            {
                                all.Add(new InstalledWidget(
                                    package.Id,
                                    widget.Id,
                                    package.Version,
                                    widget.Title,
                                    widget.Description,
                                    widget.Icon,
                                    IsEnabled(package.Id, widget.Id, false),
                                    "l1",
                                    granted,
                                    null,
                                    string.Empty,
                                    string.Empty,
                                    package.L1 != null && !string.IsNullOrEmpty(package.L1.Entry)));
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

        public Task<WidgetInstallResult> InstallAsync(string sourcePath, IEnumerable<string> grantedDomains, CancellationToken cancellationToken)
        {
            return InstallAsync(sourcePath, grantedDomains, false, cancellationToken);
        }

        public string AddTrustedKeySource(string keyId, string source)
        {
            return _packages.AddTrustedKeySource(keyId, source);
        }

        public async Task<WidgetInstallResult> InstallAsync(string sourcePath, IEnumerable<string> grantedDomains, bool allowUnsigned, CancellationToken cancellationToken)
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
                if (IsPlainTextMlp(sourcePath))
                {
                    return await InstallPlainTextMlpAsync(sourcePath, grantedDomains, cancellationToken).ConfigureAwait(false);
                }

                return await InstallPackageAsync(sourcePath, grantedDomains, allowUnsigned, cancellationToken).ConfigureAwait(false);
            }

            return await InstallJsonAsync(sourcePath, grantedDomains, cancellationToken).ConfigureAwait(false);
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
                PlainTextRegistration registration;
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

                    snapshot = SnapshotOf(manifest, widget, ReadGrantedHosts(pluginId, manifest.Hosts));
                }
                else if (_declarative.TryGetValue(pluginId, out registration))
                {
                    L0WidgetPrimitive widget = FindWidget(registration.Manifest, widgetId);
                    string key = EnabledKey(pluginId, widgetId);
                    if (_settings.GetBool(key, false) != enabled)
                    {
                        _settings.Set(key, enabled);
                        _settings.SaveNow();
                        changed = true;
                    }

                    snapshot = SnapshotOfPlainText(registration, widget);
                }
                else
                {
                    MlpPackage package = _packages.GetActive(pluginId);
                    if (package == null)
                    {
                        throw new KeyNotFoundException("widget plugin is not installed: " + pluginId);
                    }

                    string key = EnabledKey(pluginId, widgetId);
                    bool previous = _settings.GetBool(key, false);
                    snapshot = SetPackageEnabled(package, widgetId, enabled);
                    changed = previous != enabled;
                }
            }
            finally
            {
                _gate.Release();
            }

            if (!enabled)
            {
                await StopL1SessionsAsync(pluginId).ConfigureAwait(false);
                if (HostBridge != null)
                {
                    HostBridge.ClearThemeOverride(pluginId);
                }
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

            var l1Versions = new List<string>();
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                L0PluginManifest manifest;
                PlainTextRegistration registration;
                if (_plugins.TryGetValue(pluginId, out manifest))
                {
                    TryDelete(Path.Combine(_installDirectory, manifest.Id + ".json"));
                    foreach (L0WidgetPrimitive widget in WidgetsOf(manifest))
                    {
                        _settings.Remove(EnabledKey(manifest.Id, widget.Id));
                    }

                    _settings.Remove(HostsSettingKey(pluginId));
                    _plugins.Remove(pluginId);
                }
                else if (_declarative.TryGetValue(pluginId, out registration))
                {
                    TryDelete(DeclarativeCopyPath(pluginId));
                    TryDelete(DeclarativeSourcePath(pluginId));
                    foreach (L0WidgetPrimitive widget in WidgetsOf(registration.Manifest))
                    {
                        _settings.Remove(EnabledKey(pluginId, widget.Id));
                    }

                    _settings.Remove(HostsSettingKey(pluginId));
                    _declarative.Remove(pluginId);
                    RebuildWatchersLocked();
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

                    if (package.Kind == "l1" && !string.IsNullOrEmpty(package.L1.Entry))
                    {
                        string packageDirectory = Path.Combine(_packages.PackagesDirectory, pluginId);
                        if (Directory.Exists(packageDirectory))
                        {
                            foreach (string child in Directory.GetDirectories(packageDirectory))
                            {
                                l1Versions.Add(Path.GetFileName(child));
                            }
                        }
                    }

                    try
                    {
                        await StopL1SessionsAsync(pluginId).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("L1 session stop before uninstall failed for " + pluginId + ": " + ex.Message);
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

            if (HostBridge != null)
            {
                HostBridge.ClearThemeOverride(pluginId);
            }

            DeleteAppContainerProfiles(pluginId, l1Versions);
            RaiseChanged();
        }

        public async Task<L1WidgetRenderSnapshot> RenderWidgetAsync(
            string pluginId,
            string widgetId,
            string stateJson,
            CancellationToken cancellationToken)
        {
            var payload = JNode.CreateObject();
            payload["widgetId"] = JNode.CreateString(widgetId);
            payload["state"] = ParseJsonSafe(stateJson);
            string json = await InvokeL1RawAsync(pluginId, widgetId, "widget.render", payload.Serialize(), cancellationToken).ConfigureAwait(false);
            return ParseRenderSnapshot(json, pluginId);
        }

        public async Task<L1WidgetRenderSnapshot> DispatchWidgetEventAsync(
            string pluginId,
            string widgetId,
            string eventId,
            string payloadJson,
            string stateJson,
            CancellationToken cancellationToken)
        {
            var payload = JNode.CreateObject();
            payload["widgetId"] = JNode.CreateString(widgetId);
            payload["eventId"] = JNode.CreateString(eventId ?? string.Empty);
            payload["payload"] = ParseJsonSafe(payloadJson);
            payload["state"] = ParseJsonSafe(stateJson);
            string json = await InvokeL1RawAsync(pluginId, widgetId, "widget.event", payload.Serialize(), cancellationToken).ConfigureAwait(false);
            return ParseRenderSnapshot(json, pluginId);
        }

        public Task<string> InvokeL1Async(string pluginId, string widgetId, string method, string argumentsJson, CancellationToken cancellationToken)
        {
            var payload = JNode.CreateObject();
            payload["widgetId"] = JNode.CreateString(widgetId);
            payload["method"] = JNode.CreateString(method);
            payload["argumentsJson"] = JNode.CreateString(argumentsJson);
            return InvokeL1RawAsync(pluginId, widgetId, "widget.invoke", payload.Serialize(), cancellationToken);
        }

        private async Task<string> InvokeL1RawAsync(string pluginId, string widgetId, string rpcMethod, string payloadJson, CancellationToken cancellationToken)
        {
            MlpPackage package = _packages.GetActive(pluginId);
            if (package == null || package.Kind != "l1" || string.IsNullOrEmpty(package.L1.Entry))
            {
                throw new KeyNotFoundException("installed L1 package was not found: " + pluginId);
            }

            bool declared = false;
            foreach (L0WidgetPrimitive widget in package.L1.Widgets)
            {
                if (widget.Id == widgetId)
                {
                    declared = true;
                    break;
                }
            }

            if (!declared)
            {
                throw new KeyNotFoundException("widget was not found: " + widgetId);
            }

            if (!IsEnabled(pluginId, widgetId, false))
            {
                throw new InvalidOperationException(L.Widgets.ErrorPluginDisabled);
            }

            var manifest = _packages.PrepareL1Load(pluginId, out string assemblyPath);
            string hostPath;
            try
            {
                hostPath = L1.PluginHostOptions.ResolveDefaultHostPath(_settings);
            }
            catch (FileNotFoundException)
            {
                hostPath = await new L1.PluginHostRuntimeDownloader(_settings).EnsureAvailableAsync(cancellationToken).ConfigureAwait(false);
            }

            var domains = new List<string>();
            foreach (WidgetPermission permission in manifest.Permissions)
            {
                if (permission.Type == "network")
                {
                    domains.Add(permission.Domain);
                }
            }

            var options = new L1.PluginHostOptions(hostPath);
            if (assemblyPath.EndsWith(".wasm", StringComparison.OrdinalIgnoreCase))
            {
                string selfExe = L1.PluginHostOptions.ResolveSelfHostExecutable();
                if (!string.IsNullOrEmpty(selfExe))
                {
                    options = new L1.PluginHostOptions(selfExe) { UseSelfHost = true };
                }
            }

            L1WidgetSession session = GetOrCreateL1Session(pluginId, assemblyPath);
            await session.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                L1.L1PluginProcess process = session.Process;
                if (!IsEnabled(pluginId, widgetId, false))
                {
                    throw new InvalidOperationException(L.Widgets.ErrorPluginDisabled);
                }

                if (process == null || !process.IsRunning)
                {
                    session.DisposeResourcesCore();
                    string dataDirectory = Path.Combine(Path.GetDirectoryName(assemblyPath) ?? _installDirectory, "data");
                    var proxy = new L1.MainProcessHttpProxy(domains);
                    var bridge = new L1.MainProcessHostBridge(pluginId, dataDirectory, proxy, HostBridge);
                    process = new L1.L1PluginProcess(manifest, assemblyPath, options, bridge.HandleAsync);
                    try
                    {
                        await process.StartAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch
                    {
                        try { process.Dispose(); } catch { }
                        bridge.Dispose();
                        throw;
                    }

                    session.Bridge = bridge;
                    session.Process = process;
                }

                return await process.InvokeAsync(rpcMethod, payloadJson, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (ex is L1.PluginException || session.Process == null || !session.Process.IsRunning)
                {
                    RemoveL1Session(pluginId, session);
                    session.DisposeResourcesCore();
                }

                throw;
            }
            finally
            {
                session.Gate.Release();
            }
        }

        private L1WidgetRenderSnapshot ParseRenderSnapshot(string json, string pluginId)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            JNode root = JNode.Parse(json);
            if (root == null || root.Type != JNodeType.Object || root["layout"] == null)
            {
                return null;
            }

            string slot = root["slot"] != null && root["slot"].Type == JNodeType.String ? root["slot"].AsString() : "home.right";
            if (!string.Equals(slot, "home.right", StringComparison.Ordinal))
            {
                return null;
            }

            string size = root["size"] != null && root["size"].Type == JNodeType.String ? root["size"].AsString() : "md";
            if (size != "sm" && size != "md" && size != "lg")
            {
                size = "md";
            }

            var supportedSizes = new List<string>();
            JNode sizesNode = root["sizes"];
            if (sizesNode != null && sizesNode.Type == JNodeType.Array)
            {
                for (int i = 0; i < sizesNode.Count; i++)
                {
                    JNode item = sizesNode.Get(i);
                    if (item != null && item.Type == JNodeType.String)
                    {
                        string val = item.AsString();
                        if ((val == "sm" || val == "md" || val == "lg") && !supportedSizes.Contains(val))
                        {
                            supportedSizes.Add(val);
                        }
                    }
                }
            }

            if (supportedSizes.Count == 0)
            {
                supportedSizes.Add(size);
            }

            var slots = new Dictionary<string, WidgetSlotDefinition>(StringComparer.Ordinal);
            WidgetLayoutNodeDefinition layout = L0ManifestParser.ParseLayoutJson(root["layout"], slots);
            var contribution = new WidgetContributionDefinition
            {
                Slot = slot,
                Size = size,
                SupportedSizes = supportedSizes,
                CacheSeconds = 60,
                Slots = slots,
                StartupActions = new List<WidgetFetchActionDefinition>(),
                Layout = layout,
            };

            IList<WidgetNormalMapAsset> assets = new List<WidgetNormalMapAsset>();
            lock (_l1SessionsLock)
            {
                L1WidgetSession session;
                if (_l1Sessions.TryGetValue(pluginId, out session) && session.Bridge != null)
                {
                    assets = session.Bridge.SnapshotAssets();
                }
            }

            return new L1WidgetRenderSnapshot(contribution, assets);
        }

        private static JNode ParseJsonSafe(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return JNode.CreateObject();
            }

            try
            {
                return JNode.Parse(json);
            }
            catch
            {
                return JNode.CreateObject();
            }
        }

        public void Dispose()
        {
            _gate.Wait();
            try
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                L.Changed -= OnLocalizationChanged;
                DisposeWatchersLocked();
                lock (_reloadSync)
                {
                    if (_reloadTimer != null)
                    {
                        _reloadTimer.Dispose();
                        _reloadTimer = null;
                    }

                    _pendingReloads.Clear();
                }
            }
            finally
            {
                _gate.Release();
            }

            StopAllL1Sessions();
            _gate.Dispose();
        }

        private L1WidgetSession GetOrCreateL1Session(string pluginId, string assemblyPath)
        {
            L1WidgetSession stale = null;
            L1WidgetSession result;
            lock (_l1SessionsLock)
            {
                L1WidgetSession existing;
                if (_l1Sessions.TryGetValue(pluginId, out existing))
                {
                    if (string.Equals(existing.AssemblyPath, assemblyPath, StringComparison.OrdinalIgnoreCase))
                    {
                        return existing;
                    }

                    _l1Sessions.Remove(pluginId);
                    stale = existing;
                }

                result = new L1WidgetSession { AssemblyPath = assemblyPath };
                _l1Sessions[pluginId] = result;
            }

            if (stale != null)
            {
                stale.DisposeResourcesAsync().GetAwaiter().GetResult();
            }

            return result;
        }

        private void RemoveL1Session(string pluginId, L1WidgetSession session)
        {
            lock (_l1SessionsLock)
            {
                L1WidgetSession current;
                if (_l1Sessions.TryGetValue(pluginId, out current) && ReferenceEquals(current, session))
                {
                    _l1Sessions.Remove(pluginId);
                }
            }
        }

        internal Func<string, Task> L1SessionsStopHookForTests { get; set; }

        private async Task StopL1SessionsAsync(string pluginId)
        {
            var removed = new List<L1WidgetSession>();
            lock (_l1SessionsLock)
            {
                var keys = new List<string>(_l1Sessions.Keys);
                foreach (string key in keys)
                {
                    if (string.Equals(key, pluginId, StringComparison.Ordinal))
                    {
                        removed.Add(_l1Sessions[key]);
                        _l1Sessions.Remove(key);
                    }
                }
            }

            foreach (L1WidgetSession session in removed)
            {
                await session.DisposeResourcesAsync().ConfigureAwait(false);
            }

            Func<string, Task> hook = L1SessionsStopHookForTests;
            if (hook != null)
            {
                await hook(pluginId).ConfigureAwait(false);
            }
        }

        private void StopAllL1Sessions()
        {
            List<L1WidgetSession> removed;
            lock (_l1SessionsLock)
            {
                removed = new List<L1WidgetSession>(_l1Sessions.Values);
                _l1Sessions.Clear();
            }

            foreach (L1WidgetSession session in removed)
            {
                session.DisposeResourcesAsync().GetAwaiter().GetResult();
            }
        }

        private static void DeleteAppContainerProfiles(string pluginId, List<string> versions)
        {
            if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
            {
                return;
            }

            foreach (string version in versions)
            {
                try
                {
                    L1.WindowsAppContainerLauncher.DeleteProfile(pluginId, version);
                }
                catch (Exception ex)
                {
                    Log.Warn("AppContainer profile cleanup skipped for " + pluginId + ": " + ex.Message);
                }
            }
        }

        private sealed class L1WidgetSession
        {
            public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
            public string AssemblyPath;
            public L1.L1PluginProcess Process;
            public L1.MainProcessHostBridge Bridge;

            public async Task DisposeResourcesAsync()
            {
                await Gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    DisposeResourcesCore();
                }
                finally
                {
                    Gate.Release();
                }
            }

            public void DisposeResourcesCore()
            {
                L1.L1PluginProcess process = Process;
                Process = null;
                L1.MainProcessHostBridge bridge = Bridge;
                Bridge = null;
                if (process != null)
                {
                    try { process.Dispose(); } catch { }
                }

                if (bridge != null)
                {
                    try { bridge.Dispose(); } catch { }
                }
            }
        }

        private async Task<WidgetInstallResult> InstallJsonAsync(
            string sourcePath,
            IEnumerable<string> grantedHosts,
            CancellationToken cancellationToken)
        {
            if (new FileInfo(sourcePath).Length > ManifestJson.MaximumBytes)
            {
                throw new PluginManifestException("manifest exceeds 1 MiB");
            }

            string json = File.ReadAllText(sourcePath, Encoding.UTF8);
            L0PluginManifest manifest = ParseAndValidateHostVersion(json);
            List<L0WidgetPrimitive> widgets = WidgetsOf(manifest);
            if (widgets.Count == 0)
            {
                throw new PluginManifestException("manifest contains no widget primitive");
            }

            List<string> authorizedHosts = RequireGrantedHosts(manifest, grantedHosts);

            WidgetInstallResult result;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                cancellationToken.ThrowIfCancellationRequested();
                if (_plugins.ContainsKey(manifest.Id) || _declarative.ContainsKey(manifest.Id)
                    || !string.IsNullOrEmpty(_settings.GetString(ActiveKey(manifest.Id), string.Empty))
                    || _packages.GetActive(manifest.Id) != null)
                {
                    throw new InvalidOperationException("widget plugin is already installed: " + manifest.Id);
                }

                Directory.CreateDirectory(_installDirectory);
                string target = Path.Combine(_installDirectory, manifest.Id + ".json");
                WriteAtomic(target, json);
                _plugins.Add(manifest.Id, manifest);
                foreach (L0WidgetPrimitive widget in widgets)
                {
                    _settings.Set(EnabledKey(manifest.Id, widget.Id), false);
                }

                _settings.Set(HostsSettingKey(manifest.Id), string.Join(",", authorizedHosts));
                _settings.SaveNow();
                result = new WidgetInstallResult(manifest.Id, manifest.Version, SnapshotsOf(manifest, authorizedHosts));
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
            return result;
        }

        private async Task<WidgetInstallResult> InstallPlainTextMlpAsync(
            string sourcePath,
            IEnumerable<string> grantedHosts,
            CancellationToken cancellationToken)
        {
            if (new FileInfo(sourcePath).Length > ManifestJson.MaximumBytes)
            {
                throw new PluginManifestException("manifest exceeds 1 MiB");
            }

            string fullSourcePath = Path.GetFullPath(sourcePath);
            string json = File.ReadAllText(fullSourcePath, Encoding.UTF8);
            L0PluginManifest manifest = ParseAndValidateHostVersion(json);
            List<L0WidgetPrimitive> widgets = WidgetsOf(manifest);
            if (widgets.Count == 0)
            {
                throw new PluginManifestException("manifest contains no widget primitive");
            }

            List<string> authorizedHosts = RequireGrantedHosts(manifest, grantedHosts);

            WidgetInstallResult result;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureLoaded();
                cancellationToken.ThrowIfCancellationRequested();
                PlainTextRegistration existing;
                bool foundExisting = _declarative.TryGetValue(manifest.Id, out existing);
                bool reimport = foundExisting && string.Equals(existing.SourcePath, fullSourcePath, StringComparison.OrdinalIgnoreCase);
                if (foundExisting && !reimport)
                {
                    throw new InvalidOperationException("widget plugin is already installed from another source: " + manifest.Id);
                }

                if (_plugins.ContainsKey(manifest.Id) || !string.IsNullOrEmpty(_settings.GetString(ActiveKey(manifest.Id), string.Empty))
                    || _packages.GetActive(manifest.Id) != null || Directory.Exists(Path.Combine(_packages.PackagesDirectory, manifest.Id)))
                {
                    throw new InvalidOperationException("widget plugin is already installed: " + manifest.Id);
                }

                Directory.CreateDirectory(_installDirectory);
                WriteAtomic(DeclarativeCopyPath(manifest.Id), json);
                WriteAtomic(DeclarativeSourcePath(manifest.Id), fullSourcePath);
                foreach (L0WidgetPrimitive widget in widgets)
                {
                    string key = EnabledKey(manifest.Id, widget.Id);
                    if (!reimport || _settings.GetNode(key) == null)
                    {
                        _settings.Set(key, false);
                    }
                }

                _settings.Set(HostsSettingKey(manifest.Id), string.Join(",", authorizedHosts));
                _settings.SaveNow();
                var registration = new PlainTextRegistration
                {
                    Manifest = manifest,
                    GrantedHosts = authorizedHosts,
                    SourcePath = fullSourcePath,
                    SourceText = json
                };
                _declarative[manifest.Id] = registration;
                RebuildWatchersLocked();
                result = new WidgetInstallResult(manifest.Id, manifest.Version, SnapshotsOfPlainText(registration));
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
            return result;
        }

        private async Task<WidgetInstallResult> InstallPackageAsync(
            string sourcePath,
            IEnumerable<string> grantedDomains,
            bool allowUnsigned,
            CancellationToken cancellationToken)
        {
            WidgetInstallResult result;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                MlpPackage package = _packages.Install(sourcePath, grantedDomains, allowUnsigned);
                if (package.Kind == "l0" && !string.IsNullOrEmpty(package.L0.MinHostVersion)
                    && ManifestValidation.CompareSemVerCore(package.L0.MinHostVersion, _hostVersion) > 0)
                {
                    _packages.Uninstall(package.Id);
                    throw new PluginManifestException("manifest requires newer host version: " + package.L0.MinHostVersion);
                }

                IEnumerable<L0WidgetPrimitive> widgets = package.Kind == "l0"
                    ? WidgetsOf(package.L0)
                    : package.L1.Widgets;
                IList<string> granted = new List<string>(_packages.GrantedDomains(package.Id, package.Version));
                var snapshots = new List<InstalledWidget>();
                bool hasExecutableEntry = package.Kind == "l1" && package.L1 != null && !string.IsNullOrEmpty(package.L1.Entry);
                foreach (L0WidgetPrimitive widget in widgets)
                {
                    _settings.Set(EnabledKey(package.Id, widget.Id), false);
                    snapshots.Add(new InstalledWidget(
                        package.Id,
                        widget.Id,
                        package.Version,
                        package.Kind == "l0" ? Localize(package.L0, widget.Title) : widget.Title,
                        package.Kind == "l0" ? Localize(package.L0, widget.Description) : widget.Description,
                        widget.Icon,
                        false,
                        package.Kind,
                        granted,
                        package.Kind == "l0" ? WidgetContributionSnapshot.Copy(widget.Contribution, value => Localize(package.L0, value)) : null,
                        package.Kind == "l0" ? package.L0.Author : string.Empty,
                        package.Kind == "l0" ? package.L0.MinHostVersion : string.Empty,
                        hasExecutableEntry));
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

        private L0PluginManifest ParseAndValidateHostVersion(string json)
        {
            L0PluginManifest manifest = L0ManifestParser.Parse(json);
            EnsureHostVersion(manifest);
            return manifest;
        }

        private void EnsureHostVersion(L0PluginManifest manifest)
        {
            if (!string.IsNullOrEmpty(manifest.MinHostVersion)
                && ManifestValidation.CompareSemVerCore(manifest.MinHostVersion, _hostVersion) > 0)
            {
                throw new PluginManifestException("manifest requires newer host version: " + manifest.MinHostVersion);
            }
        }

        private static List<string> RequireGrantedHosts(L0PluginManifest manifest, IEnumerable<string> grantedHosts)
        {
            var granted = new HashSet<string>(grantedHosts ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var required = new List<string>(manifest.Hosts);
            required.Sort(StringComparer.Ordinal);
            var missing = new List<string>();
            foreach (string host in required)
            {
                if (!granted.Contains(host))
                {
                    missing.Add(host);
                }
            }

            if (missing.Count > 0)
            {
                throw new WidgetPackageException("permission", "network hosts were not granted", missing);
            }

            return required;
        }

        private InstalledWidget SetPackageEnabled(MlpPackage package, string widgetId, bool enabled)
        {
            IList<string> granted = new List<string>(_packages.GrantedDomains(package.Id, package.Version));
            foreach (L0WidgetPrimitive widget in package.Kind == "l0" ? WidgetsOf(package.L0) : package.L1.Widgets)
            {
                if (widget.Id == widgetId)
                {
                    _settings.Set(EnabledKey(package.Id, widgetId), enabled);
                    _settings.SaveNow();
                    L0PluginManifest l0 = package.Kind == "l0" ? package.L0 : null;
                    return new InstalledWidget(
                        package.Id,
                        widget.Id,
                        package.Version,
                        l0 == null ? widget.Title : Localize(l0, widget.Title),
                        l0 == null ? widget.Description : Localize(l0, widget.Description),
                        widget.Icon,
                        enabled,
                        package.Kind,
                        granted,
                        l0 == null ? null : WidgetContributionSnapshot.Copy(widget.Contribution, value => Localize(l0, value)),
                        l0 == null ? string.Empty : l0.Author,
                        l0 == null ? string.Empty : l0.MinHostVersion);
                }
            }

            throw new KeyNotFoundException("widget was not found: " + widgetId);
        }

        private bool IsEnabled(string pluginId, string widgetId, bool fallback)
        {
            return _settings.GetBool(EnabledKey(pluginId, widgetId), fallback);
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
                    L0PluginManifest manifest = ParseAndValidateHostVersion(File.ReadAllText(path, Encoding.UTF8));
                    if (WidgetsOf(manifest).Count == 0 || _plugins.ContainsKey(manifest.Id) || _declarative.ContainsKey(manifest.Id))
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

            foreach (string copyPath in Directory.GetFiles(_installDirectory, "*.mlp"))
            {
                try
                {
                    string sourcePath = ReadSidecarSource(copyPath);
                    string json = null;
                    L0PluginManifest manifest = null;
                    if (sourcePath != null && File.Exists(sourcePath))
                    {
                        try
                        {
                            string expectedId = Path.GetFileNameWithoutExtension(copyPath);
                            string candidateJson = File.ReadAllText(sourcePath, Encoding.UTF8);
                            L0PluginManifest candidateManifest = ParseAndValidateHostVersion(candidateJson);
                            if (string.Equals(candidateManifest.Id, expectedId, StringComparison.Ordinal)
                                && !IsHostGrantMissing(candidateManifest) && WidgetsOf(candidateManifest).Count > 0)
                            {
                                json = candidateJson;
                                manifest = candidateManifest;
                            }
                            else
                            {
                                Log.Warn("L0 widget external source requires ungranted hosts, falling back to internal copy: " + copyPath);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Warn("L0 widget external source failed to load, falling back to internal copy: " + copyPath + " (" + ex.Message + ")");
                        }
                    }

                    if (manifest == null)
                    {
                        json = File.ReadAllText(copyPath, Encoding.UTF8);
                        manifest = ParseAndValidateHostVersion(json);
                    }

                    if (WidgetsOf(manifest).Count == 0 || _plugins.ContainsKey(manifest.Id) || _declarative.ContainsKey(manifest.Id))
                    {
                        Log.Warn("L0 widget plugin skipped: " + copyPath);
                        continue;
                    }

                    _declarative.Add(manifest.Id, new PlainTextRegistration
                    {
                        Manifest = manifest,
                        GrantedHosts = ReadGrantedHosts(manifest.Id, manifest.Hosts),
                        SourcePath = sourcePath != null ? Path.GetFullPath(sourcePath) : null,
                        SourceText = json
                    });
                }
                catch (Exception ex)
                {
                    Log.Warn("L0 widget plugin failed to load: " + copyPath + " (" + ex.Message + ")");
                }
            }

            RebuildWatchersLocked();
        }

        private bool IsHostGrantMissing(L0PluginManifest manifest)
        {
            List<string> granted = ReadGrantedHostsRaw(manifest.Id);
            foreach (string host in manifest.Hosts)
            {
                if (!granted.Contains(host))
                {
                    return true;
                }
            }

            return false;
        }

        private List<string> ReadGrantedHostsRaw(string pluginId)
        {
            var result = new List<string>();
            string raw = _settings.GetString(HostsSettingKey(pluginId), string.Empty);
            foreach (string part in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                result.Add(part);
            }

            return result;
        }

        private List<string> ReadGrantedHosts(string pluginId, IList<string> declaredHosts)
        {
            var granted = new HashSet<string>(ReadGrantedHostsRaw(pluginId), StringComparer.Ordinal);
            var effective = new List<string>();
            if (declaredHosts != null)
            {
                foreach (string host in declaredHosts)
                {
                    if (granted.Contains(host))
                    {
                        effective.Add(host);
                    }
                }
            }

            return effective;
        }

        private string ReadSidecarSource(string copyPath)
        {
            string id = Path.GetFileNameWithoutExtension(copyPath);
            string sourceFile = DeclarativeSourcePath(id);
            if (!File.Exists(sourceFile))
            {
                return null;
            }

            string value = File.ReadAllText(sourceFile, Encoding.UTF8).Trim();
            return value.Length == 0 ? null : value;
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
                L0PluginManifest manifest = _plugins[pluginId];
                list.AddRange(SnapshotsOf(manifest, ReadGrantedHosts(manifest.Id, manifest.Hosts)));
            }

            return list;
        }

        private List<InstalledWidget> SnapshotsOf(L0PluginManifest manifest, IList<string> grantedHosts)
        {
            var list = new List<InstalledWidget>();
            foreach (L0WidgetPrimitive widget in WidgetsOf(manifest))
            {
                list.Add(SnapshotOf(manifest, widget, grantedHosts));
            }

            return list;
        }

        private InstalledWidget SnapshotOf(L0PluginManifest manifest, L0WidgetPrimitive widget, IList<string> grantedHosts)
        {
            return new InstalledWidget(
                manifest.Id,
                widget.Id,
                manifest.Version,
                Localize(manifest, widget.Title),
                Localize(manifest, widget.Description),
                widget.Icon,
                _settings.GetBool(EnabledKey(manifest.Id, widget.Id), false),
                "l0",
                grantedHosts,
                WidgetContributionSnapshot.Copy(widget.Contribution, value => Localize(manifest, value)),
                manifest.Author,
                manifest.MinHostVersion);
        }

        private List<InstalledWidget> SnapshotsOfPlainText(PlainTextRegistration registration)
        {
            var list = new List<InstalledWidget>();
            foreach (L0WidgetPrimitive widget in WidgetsOf(registration.Manifest))
            {
                list.Add(SnapshotOfPlainText(registration, widget));
            }

            return list;
        }

        private InstalledWidget SnapshotOfPlainText(PlainTextRegistration registration, L0WidgetPrimitive widget)
        {
            L0PluginManifest manifest = registration.Manifest;
            return new InstalledWidget(
                manifest.Id,
                widget.Id,
                manifest.Version,
                Localize(manifest, widget.Title),
                Localize(manifest, widget.Description),
                widget.Icon,
                _settings.GetBool(EnabledKey(manifest.Id, widget.Id), false),
                "l0",
                registration.GrantedHosts,
                WidgetContributionSnapshot.Copy(widget.Contribution, value => Localize(manifest, value)),
                manifest.Author,
                manifest.MinHostVersion);
        }

        private static string Localize(L0PluginManifest manifest, string value)
        {
            if (string.IsNullOrEmpty(value) || value[0] != '@' || value.Length == 1)
            {
                return value;
            }

            string key = value.Substring(1);
            foreach (char c in key)
            {
                if (char.IsWhiteSpace(c))
                {
                    return value;
                }
            }

            var locales = new List<L0LocalePrimitive>();
            foreach (L0Primitive primitive in manifest.Primitives)
            {
                L0LocalePrimitive locale = primitive as L0LocalePrimitive;
                if (locale != null)
                {
                    locales.Add(locale);
                }
            }

            string culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
            string result;
            if (TryLocaleValue(locales, culture, key, out result))
            {
                return result;
            }

            if (locales.Count > 0 && !string.Equals(culture, "zh-CN", StringComparison.OrdinalIgnoreCase))
            {
                Log.Warn("L0 plugin locale key missing in " + culture + ", falling back to zh-CN: " + manifest.Id + ":" + key);
            }

            if (TryLocaleValue(locales, "zh-CN", key, out result))
            {
                return result;
            }

            foreach (L0LocalePrimitive locale in locales)
            {
                if (locale.Entries.TryGetValue(key, out result))
                {
                    return result;
                }
            }

            Log.Warn("L0 plugin locale key not found: " + manifest.Id + ":" + key);
            return value;
        }

        private static bool TryLocaleValue(IEnumerable<L0LocalePrimitive> locales, string culture, string key, out string value)
        {
            foreach (L0LocalePrimitive locale in locales)
            {
                if (string.Equals(locale.Culture, culture, StringComparison.OrdinalIgnoreCase)
                    && locale.Entries.TryGetValue(key, out value))
                {
                    return true;
                }
            }

            value = null;
            return false;
        }

        private void QueueReload(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath))
            {
                return;
            }

            lock (_reloadSync)
            {
                if (_disposed || !_watchedSources.Contains(fullPath))
                {
                    return;
                }

                _pendingReloads.Add(fullPath);
                if (_reloadTimer == null)
                {
                    _reloadTimer = new Timer(OnReloadTimer, null, Timeout.Infinite, Timeout.Infinite);
                }

                _reloadTimer.Change(ReloadDebounceMilliseconds, Timeout.Infinite);
            }
        }

        private void OnReloadTimer(object state)
        {
            var paths = new List<string>();
            lock (_reloadSync)
            {
                if (_disposed)
                {
                    return;
                }

                paths.AddRange(_pendingReloads);
                _pendingReloads.Clear();
            }

            bool notified = false;
            foreach (string path in paths)
            {
                if (ReloadSource(path))
                {
                    notified = true;
                }
            }

            if (notified)
            {
                RaiseChanged();
            }
        }

        private bool ReloadSource(string path)
        {
            string json = null;
            for (int attempt = 0; attempt < ReloadRetryCount; attempt++)
            {
                try
                {
                    if (new FileInfo(path).Length > ManifestJson.MaximumBytes)
                    {
                        Log.Warn("L0 widget hot reload exceeds size limit: " + path);
                        return false;
                    }

                    json = File.ReadAllText(path, Encoding.UTF8);
                    break;
                }
                catch (Exception ex)
                {
                    if ((ex is IOException || ex is UnauthorizedAccessException) && attempt + 1 < ReloadRetryCount)
                    {
                        Thread.Sleep(ReloadRetryDelayMilliseconds);
                        continue;
                    }

                    Log.Warn("L0 widget hot reload read failed: " + path + " (" + ex.Message + ")");
                    return false;
                }
            }

            if (json == null)
            {
                return false;
            }

            L0PluginManifest parsed;
            try
            {
                parsed = ParseAndValidateHostVersion(json);
                if (WidgetsOf(parsed).Count == 0)
                {
                    throw new PluginManifestException("manifest contains no widget primitive");
                }
            }
            catch (Exception ex)
            {
                Log.Warn("L0 widget hot reload rejected: " + path + " (" + ex.Message + ")");
                return false;
            }

            _gate.Wait();
            try
            {
                if (_disposed || !_loaded)
                {
                    return false;
                }

                foreach (PlainTextRegistration registration in _declarative.Values)
                {
                    if (!string.Equals(registration.SourcePath, path, StringComparison.OrdinalIgnoreCase)
                        || registration.Manifest.Id != parsed.Id)
                    {
                        continue;
                    }

                    foreach (string host in parsed.Hosts)
                    {
                        if (!registration.GrantedHosts.Contains(host))
                        {
                            Log.Warn("L0 widget hot reload requests ungranted host: " + host);
                            return false;
                        }
                    }

                    if (string.Equals(registration.SourceText, json, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    WriteAtomic(DeclarativeCopyPath(registration.Manifest.Id), json);
                    foreach (L0WidgetPrimitive widget in WidgetsOf(parsed))
                    {
                        string key = EnabledKey(parsed.Id, widget.Id);
                        if (_settings.GetNode(key) == null)
                        {
                            _settings.Set(key, false);
                        }
                    }

                    _settings.SaveNow();
                    registration.Manifest = parsed;
                    registration.SourceText = json;
                    return true;
                }

                return false;
            }
            finally
            {
                _gate.Release();
            }
        }

        private void RebuildWatchersLocked()
        {
            DisposeWatchersLocked();
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (_reloadSync)
            {
                _watchedSources.Clear();
                foreach (PlainTextRegistration registration in _declarative.Values)
                {
                    if (string.IsNullOrEmpty(registration.SourcePath))
                    {
                        continue;
                    }

                    string directory = Path.GetDirectoryName(registration.SourcePath);
                    if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
                    {
                        directories.Add(directory);
                        _watchedSources.Add(registration.SourcePath);
                    }
                }

                foreach (string directory in directories)
                {
                    try
                    {
                        var watcher = new FileSystemWatcher(directory, "*.mlp")
                        {
                            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                            EnableRaisingEvents = true
                        };
                        watcher.Changed += OnWatchedFile;
                        watcher.Created += OnWatchedFile;
                        watcher.Renamed += OnWatchedFile;
                        _watchers[directory] = watcher;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("widget file watcher failed for " + directory + ": " + ex.Message);
                    }
                }
            }
        }

        private void OnWatchedFile(object sender, FileSystemEventArgs e)
        {
            QueueReload(e.FullPath);
        }

        private void DisposeWatchersLocked()
        {
            foreach (FileSystemWatcher watcher in _watchers.Values)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Changed -= OnWatchedFile;
                watcher.Created -= OnWatchedFile;
                watcher.Renamed -= OnWatchedFile;
                watcher.Dispose();
            }

            _watchers.Clear();
            lock (_reloadSync)
            {
                _watchedSources.Clear();
            }
        }

        private static bool IsPlainTextMlp(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                var buffer = new byte[4096];
                int read = stream.Read(buffer, 0, buffer.Length);
                int index = read >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF ? 3 : 0;
                while (index < read)
                {
                    byte b = buffer[index];
                    if (b == ' ' || b == '\t' || b == '\r' || b == '\n')
                    {
                        index++;
                        continue;
                    }

                    return b == (byte)'{';
                }

                return false;
            }
        }

        private static void WriteAtomic(string target, string content)
        {
            string directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (File.Exists(target))
                {
                    File.Replace(temp, target, null);
                }
                else
                {
                    File.Move(temp, target);
                }
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
        }

        private string DeclarativeCopyPath(string pluginId)
        {
            return Path.Combine(_installDirectory, pluginId + ".mlp");
        }

        private string DeclarativeSourcePath(string pluginId)
        {
            return Path.Combine(_installDirectory, pluginId + ".source");
        }

        private static string HostsSettingKey(string pluginId)
        {
            return "plugins." + pluginId + ".grantedHosts";
        }

        private static string ActiveKey(string pluginId)
        {
            return "plugins." + pluginId + ".activeVersion";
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
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void OnLocalizationChanged()
        {
            if (!_disposed)
            {
                RaiseChanged();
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

        private sealed class PlainTextRegistration
        {
            public L0PluginManifest Manifest;
            public List<string> GrantedHosts;
            public string SourcePath;
            public string SourceText;
        }
    }
}
