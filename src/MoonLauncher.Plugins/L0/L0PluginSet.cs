using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.L0
{
    public sealed class L0PluginSet
    {
        private readonly Dictionary<string, L0PluginManifest> _plugins = new Dictionary<string, L0PluginManifest>(StringComparer.Ordinal);
        private readonly L0CommandDispatcher _dispatcher;

        public L0PluginSet(L0CommandDispatcher dispatcher)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException("dispatcher");
        }

        public int Count
        {
            get { return _plugins.Count; }
        }

        public L0PluginManifest LoadFile(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException("path");
            }

            if (new FileInfo(path).Length > ManifestJson.MaximumBytes)
            {
                throw new PluginManifestException("manifest exceeds 1 MiB");
            }

            L0PluginManifest manifest = L0ManifestParser.Parse(File.ReadAllText(path));
            _plugins.Add(manifest.Id, manifest);
            return manifest;
        }

        public void ApplySettingDefaults(string pluginId, Settings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            foreach (L0Primitive primitive in Get(pluginId).Primitives)
            {
                L0SettingPrimitive setting = primitive as L0SettingPrimitive;
                if (setting == null)
                {
                    continue;
                }

                string key = SettingKey(pluginId, setting.Key);
                if (settings.GetNode(key) != null)
                {
                    continue;
                }

                Set(settings, key, setting.DefaultValue);
            }
        }

        public void SetSetting(string pluginId, string key, object value, Settings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            L0SettingPrimitive setting = FindSetting(pluginId, key);
            if (!IsValidValue(setting.ValueType, value))
            {
                throw new ArgumentException("setting value does not match its declared type", "value");
            }

            Set(settings, SettingKey(pluginId, setting.Key), value);
        }

        public Task InvokeCommandAsync(string pluginId, string commandId)
        {
            foreach (L0Primitive primitive in Get(pluginId).Primitives)
            {
                L0CommandPrimitive command = primitive as L0CommandPrimitive;
                if (command != null && command.Id == commandId)
                {
                    return _dispatcher.DispatchAsync(command);
                }
            }

            throw new KeyNotFoundException("L0 command was not found: " + commandId);
        }

        public Uri ApplyMirror(string pluginId, Uri source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            L0MirrorPrimitive best = null;
            foreach (L0Primitive primitive in Get(pluginId).Primitives)
            {
                L0MirrorPrimitive mirror = primitive as L0MirrorPrimitive;
                if (mirror == null)
                {
                    continue;
                }

                string prefix = mirror.SourcePrefix.AbsoluteUri;
                if (source.AbsoluteUri.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && (best == null || prefix.Length > best.SourcePrefix.AbsoluteUri.Length))
                {
                    best = mirror;
                }
            }

            if (best == null)
            {
                return null;
            }

            string suffix = source.AbsoluteUri.Substring(best.SourcePrefix.AbsoluteUri.Length);
            return new Uri(best.TargetPrefix.AbsoluteUri + suffix, UriKind.Absolute);
        }

        public bool TryTranslate(string pluginId, string culture, string key, out string value)
        {
            value = null;
            foreach (L0Primitive primitive in Get(pluginId).Primitives)
            {
                L0LocalePrimitive locale = primitive as L0LocalePrimitive;
                if (locale != null && string.Equals(locale.Culture, culture, StringComparison.OrdinalIgnoreCase)
                    && locale.Entries.TryGetValue(key, out value))
                {
                    return true;
                }
            }

            if (!string.Equals(culture, "zh-CN", StringComparison.OrdinalIgnoreCase))
            {
                return TryTranslate(pluginId, "zh-CN", key, out value);
            }

            return false;
        }

        private L0PluginManifest Get(string pluginId)
        {
            L0PluginManifest manifest;
            if (pluginId == null || !_plugins.TryGetValue(pluginId, out manifest))
            {
                throw new KeyNotFoundException("L0 plugin was not found: " + pluginId);
            }

            return manifest;
        }

        private L0SettingPrimitive FindSetting(string pluginId, string key)
        {
            foreach (L0Primitive primitive in Get(pluginId).Primitives)
            {
                L0SettingPrimitive setting = primitive as L0SettingPrimitive;
                if (setting != null && setting.Key == key)
                {
                    return setting;
                }
            }

            throw new KeyNotFoundException("L0 setting was not found: " + key);
        }

        private static string SettingKey(string pluginId, string key)
        {
            return "plugins." + pluginId + ".settings." + key;
        }

        private static bool IsValidValue(L0SettingValueType type, object value)
        {
            if (type == L0SettingValueType.Boolean)
            {
                return value is bool;
            }

            if (type == L0SettingValueType.String)
            {
                string text = value as string;
                return text != null && text.Length > 0 && text.Length <= 8192 && !HasControl(text);
            }

            if (type == L0SettingValueType.Integer)
            {
                if (!(value is int) && !(value is long))
                {
                    return false;
                }

                long integer = value is int ? (int)value : (long)value;
                return integer >= -9007199254740991L && integer <= 9007199254740991L;
            }

            if (type == L0SettingValueType.Number && (value is double || value is int || value is long))
            {
                double number = value is double ? (double)value : Convert.ToDouble(value);
                return !double.IsNaN(number) && !double.IsInfinity(number) && Math.Abs(number) <= 9007199254740991d;
            }

            return false;
        }

        private static bool HasControl(string value)
        {
            foreach (char c in value)
            {
                if (char.IsControl(c))
                {
                    return true;
                }
            }

            return false;
        }

        private static void Set(Settings settings, string key, object value)
        {
            if (value is string)
            {
                settings.Set(key, (string)value);
            }
            else if (value is bool)
            {
                settings.Set(key, (bool)value);
            }
            else if (value is int)
            {
                settings.Set(key, (int)value);
            }
            else if (value is long)
            {
                settings.Set(key, (double)(long)value);
            }
            else
            {
                settings.Set(key, (double)value);
            }
        }
    }
}
