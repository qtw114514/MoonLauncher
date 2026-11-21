using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Localization
{
    public sealed class Localizer
    {
        private const string ResourcePrefix = "MoonLauncher.Core.Localization.Strings.";
        private const char KeySeparator = '.';

        private readonly Dictionary<string, Dictionary<string, string>> _tables =
            new Dictionary<string, Dictionary<string, string>>();

        public Localizer()
        {
        }

        internal Localizer(Dictionary<string, Dictionary<string, string>> tables)
        {
            foreach (var pair in tables)
            {
                _tables[pair.Key] = pair.Value;
            }
        }

        public string Get(string culture, string key)
        {
            string value = Lookup(culture, key);
            if (value != null)
            {
                return value;
            }

            if (culture != L.FallbackCulture)
            {
                value = Lookup(L.FallbackCulture, key);
                Log.Warn("missing localization key: " + key);
            }
            else if (value == null)
            {
                Log.Warn("missing localization key: " + key);
            }

            return value ?? string.Empty;
        }

        private string Lookup(string culture, string key)
        {
            Dictionary<string, string> table = LoadTable(culture);
            if (table == null)
            {
                return null;
            }

            string value;
            return table.TryGetValue(key, out value) ? value : null;
        }

        private Dictionary<string, string> LoadTable(string culture)
        {
            lock (_tables)
            {
                Dictionary<string, string> cached;
                if (_tables.TryGetValue(culture, out cached))
                {
                    return cached;
                }
            }

            Dictionary<string, string> loaded = null;
            Assembly assembly = typeof(Localizer).Assembly;
            string resourceName = ResourcePrefix + culture + ".json";
            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream != null)
                {
                    using (var reader = new StreamReader(stream))
                    {
                        loaded = Flatten(JNode.Parse(reader.ReadToEnd()));
                    }
                }
            }

            lock (_tables)
            {
                _tables[culture] = loaded;
            }

            if (loaded == null)
            {
                Log.Warn("localization resource not found: " + resourceName);
            }

            return loaded;
        }

        private static Dictionary<string, string> Flatten(JNode root)
        {
            var table = new Dictionary<string, string>();
            if (root == null || root.Type != JNodeType.Object)
            {
                return table;
            }

            FlattenInto(root, string.Empty, table);
            return table;
        }

        private static void FlattenInto(JNode node, string prefix, Dictionary<string, string> table)
        {
            foreach (var pair in node.Properties())
            {
                string key = prefix.Length == 0 ? pair.Key : prefix + KeySeparator + pair.Key;
                if (pair.Value != null && pair.Value.Type == JNodeType.Object)
                {
                    FlattenInto(pair.Value, key, table);
                }
                else if (pair.Value != null && pair.Value.Type == JNodeType.String)
                {
                    table[key] = pair.Value.AsString();
                }
            }
        }
    }
}
