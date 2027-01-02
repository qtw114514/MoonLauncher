using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Plugins.L1.Wasm;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.L1
{
    public sealed class MainProcessHostBridge : IDisposable
    {
        private const int MaxKvKeys = 64;
        private const int MaxKvValueBytes = 16 * 1024;
        private const int MaxKvTotalBytes = 256 * 1024;

        private readonly string _pluginId;
        private readonly string _dataDirectory;
        private readonly MainProcessHttpProxy _httpProxy;
        private readonly IWidgetHostBridge _uiBridge;
        private readonly object _assetLock = new object();
        private readonly Dictionary<string, WidgetNormalMapAsset> _assets = new Dictionary<string, WidgetNormalMapAsset>(StringComparer.Ordinal);
        private readonly object _kvLock = new object();

        public MainProcessHostBridge(
            string pluginId,
            string dataDirectory,
            IWidgetHostBridge uiBridge)
            : this(pluginId, dataDirectory, null, uiBridge)
        {
        }

        internal MainProcessHostBridge(
            string pluginId,
            string dataDirectory,
            MainProcessHttpProxy httpProxy,
            IWidgetHostBridge uiBridge)
        {
            _pluginId = pluginId ?? string.Empty;
            _dataDirectory = dataDirectory;
            _httpProxy = httpProxy;
            _uiBridge = uiBridge;
        }

        public static bool IsAllowedMethod(string method)
        {
            switch (method)
            {
                case "host.http":
                case "host.state.get":
                case "host.command.run":
                case "host.kv.get":
                case "host.kv.set":
                case "host.ui.setTheme":
                case "host.ui.clearTheme":
                case "host.ui.setEffect":
                case "host.ui.setAsset":
                    return true;
                default:
                    return false;
            }
        }

        public IList<WidgetNormalMapAsset> SnapshotAssets()
        {
            lock (_assetLock)
            {
                return new List<WidgetNormalMapAsset>(_assets.Values);
            }
        }

        public async Task<string> HandleAsync(string method, string argumentsJson, CancellationToken cancellationToken)
        {
            switch (method)
            {
                case "host.http":
                    if (_httpProxy == null)
                    {
                        throw new InvalidOperationException("host.http proxy is not available");
                    }

                    return await _httpProxy.HandleAsync(method, argumentsJson, cancellationToken).ConfigureAwait(false);

                case "host.state.get":
                    return _uiBridge == null ? "{}" : (_uiBridge.GetLauncherStateJson() ?? "{}");

                case "host.command.run":
                {
                    JNode node = ParseObject(argumentsJson, "host.command.run");
                    string id = node["id"] == null ? string.Empty : ManifestValidation.KeyName(ManifestJson.String(node["id"], "id", 128), "id");
                    if (_uiBridge == null)
                    {
                        throw new InvalidOperationException("command dispatcher is not available");
                    }

                    string result = await _uiBridge.DispatchCommandAsync(id).ConfigureAwait(false);
                    return string.IsNullOrEmpty(result) ? "{\"ok\":true}" : result;
                }

                case "host.kv.get":
                    return HandleKvGet(argumentsJson);

                case "host.kv.set":
                    return HandleKvSet(argumentsJson);

                case "host.ui.setTheme":
                    return HandleSetTheme(argumentsJson);

                case "host.ui.clearTheme":
                    if (_uiBridge != null)
                    {
                        _uiBridge.ClearThemeOverride(_pluginId);
                    }

                    return "{\"ok\":true}";

                case "host.ui.setEffect":
                    return HandleSetEffect(argumentsJson);

                case "host.ui.setAsset":
                    return HandleSetAsset(argumentsJson);

                default:
                    throw new InvalidOperationException("unknown host method: " + method);
            }
        }

        private string HandleSetTheme(string argumentsJson)
        {
            JNode node = ParseObject(argumentsJson, "host.ui.setTheme");
            var def = new WidgetThemeOverrideDefinition();
            if (node["accent"] != null && node["accent"].Type == JNodeType.String)
            {
                def.Accent = node["accent"].AsString();
            }

            if (node["cornerRadiusWidget"] != null && node["cornerRadiusWidget"].Type == JNodeType.Number)
            {
                def.CornerRadiusWidget = node["cornerRadiusWidget"].AsNumber();
            }

            if (node["material"] != null && node["material"].Type == JNodeType.String)
            {
                def.Material = node["material"].AsString();
            }

            if (node["colors"] != null && node["colors"].Type == JNodeType.Object)
            {
                var colors = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, JNode> pair in node["colors"].Properties())
                {
                    if (pair.Value != null && pair.Value.Type == JNodeType.String)
                    {
                        colors[pair.Key] = pair.Value.AsString();
                    }
                }

                def.Colors = colors;
            }

            if (_uiBridge != null)
            {
                _uiBridge.ApplyThemeOverride(_pluginId, def);
            }

            return "{\"ok\":true}";
        }

        private string HandleSetEffect(string argumentsJson)
        {
            JNode node = ParseObject(argumentsJson, "host.ui.setEffect");
            string widgetId = node["widgetId"] == null ? string.Empty : ManifestValidation.Id(ManifestJson.String(node["widgetId"], "widgetId", 64), "widgetId");
            JNode effectNode = node["effect"];
            WidgetEffectGraphDefinition effect = effectNode == null || effectNode.Type == JNodeType.Null
                ? null
                : WidgetEffectParser.Parse(effectNode, "effect");
            if (_uiBridge != null)
            {
                _uiBridge.NotifyWidgetEffectUpdated(_pluginId, widgetId, effect, SnapshotAssets());
            }

            return "{\"ok\":true}";
        }

        private string HandleSetAsset(string argumentsJson)
        {
            JNode node = ParseObject(argumentsJson, "host.ui.setAsset");
            string id = ManifestValidation.KeyName(ManifestJson.String(node["id"], "id", 128), "id");
            int width = ManifestJson.Integer(node["width"], "width");
            int height = ManifestJson.Integer(node["height"], "height");
            string base64 = ManifestJson.String(node["rgbaBase64"], "rgbaBase64", WasmPluginRuntime.MaxNormalMapBytes * 2);
            if (width <= 0 || width > WasmPluginRuntime.MaxNormalMapDimension
                || height <= 0 || height > WasmPluginRuntime.MaxNormalMapDimension)
            {
                throw new ArgumentException("normal map dimensions exceed limit");
            }

            byte[] rgba = Convert.FromBase64String(base64);
            if (rgba.Length != width * height * 4 || rgba.Length > WasmPluginRuntime.MaxNormalMapBytes)
            {
                throw new ArgumentException("normal map byte size mismatch");
            }

            lock (_assetLock)
            {
                if (!_assets.ContainsKey(id) && _assets.Count >= WasmPluginRuntime.MaxAssetsPerPlugin)
                {
                    throw new InvalidOperationException("normal map asset limit reached");
                }

                _assets[id] = new WidgetNormalMapAsset
                {
                    Id = id,
                    Width = width,
                    Height = height,
                    RgbaBytes = rgba,
                };
            }

            return "{\"ok\":true}";
        }

        private string HandleKvGet(string argumentsJson)
        {
            JNode node = ParseObject(argumentsJson, "host.kv.get");
            string key = ManifestValidation.KeyName(ManifestJson.String(node["key"], "key", 128), "key");
            lock (_kvLock)
            {
                JNode store = LoadKvStore();
                JNode value = store[key];
                var result = JNode.CreateObject();
                result["key"] = JNode.CreateString(key);
                result["value"] = value == null ? JNode.CreateNull() : value;
                return result.Serialize();
            }
        }

        private string HandleKvSet(string argumentsJson)
        {
            JNode node = ParseObject(argumentsJson, "host.kv.set");
            string key = ManifestValidation.KeyName(ManifestJson.String(node["key"], "key", 128), "key");
            JNode value = node["value"];
            if (value != null && value.Type != JNodeType.Null)
            {
                int valueBytes = Encoding.UTF8.GetByteCount(value.Serialize());
                if (valueBytes > MaxKvValueBytes)
                {
                    throw new ArgumentException("host.kv.set value exceeds 16 KiB");
                }
            }

            lock (_kvLock)
            {
                JNode store = LoadKvStore();
                if (value == null || value.Type == JNodeType.Null)
                {
                    store.Remove(key);
                }
                else
                {
                    if (store[key] == null && store.Count >= MaxKvKeys)
                    {
                        throw new InvalidOperationException("host.kv key limit reached");
                    }

                    store[key] = value;
                }

                string serialized = store.Serialize();
                if (Encoding.UTF8.GetByteCount(serialized) > MaxKvTotalBytes)
                {
                    throw new InvalidOperationException("host.kv store exceeds 256 KiB");
                }

                SaveKvStore(serialized);
            }

            return "{\"ok\":true}";
        }

        private JNode LoadKvStore()
        {
            string path = KvPath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return JNode.CreateObject();
            }

            try
            {
                JNode parsed = JNode.Parse(File.ReadAllText(path, Encoding.UTF8));
                return parsed != null && parsed.Type == JNodeType.Object ? parsed : JNode.CreateObject();
            }
            catch
            {
                return JNode.CreateObject();
            }
        }

        private void SaveKvStore(string serialized)
        {
            string path = KvPath();
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, serialized, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Replace(temp, path, null);
            }
            else
            {
                File.Move(temp, path);
            }
        }

        private string KvPath()
        {
            if (string.IsNullOrEmpty(_dataDirectory))
            {
                return null;
            }

            return Path.Combine(_dataDirectory, "kv.json");
        }

        private static JNode ParseObject(string json, string context)
        {
            JNode parsed = JNode.Parse(string.IsNullOrEmpty(json) ? "{}" : json);
            if (parsed == null || parsed.Type != JNodeType.Object)
            {
                throw new ArgumentException(context + " arguments must be a JSON object");
            }

            return parsed;
        }

        public void Dispose()
        {
            if (_httpProxy != null)
            {
                _httpProxy.Dispose();
            }
        }
    }
}
