using System;
using System.Collections.Generic;
using MoonLauncher.Core.Json;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Plugins
{
    public sealed class HomeWidgetLayoutSnapshot
    {
        public HomeWidgetLayoutSnapshot()
            : this(new List<string>(), new Dictionary<string, string>(StringComparer.Ordinal))
        {
        }

        public HomeWidgetLayoutSnapshot(IList<string> order, IDictionary<string, string> sizes)
        {
            Order = order ?? new List<string>();
            Sizes = sizes ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        public IList<string> Order { get; private set; }

        public IDictionary<string, string> Sizes { get; private set; }
    }

    public interface IWidgetHomeLayoutStore
    {
        HomeWidgetLayoutSnapshot Load();
        void Save(HomeWidgetLayoutSnapshot snapshot);
        void Reset();
    }

    public sealed class HomeWidgetLayoutStore : IWidgetHomeLayoutStore
    {
        public const string SettingKey = "plugins.homeLayout";

        private readonly CoreSettings _settings;

        public HomeWidgetLayoutStore(CoreSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            _settings = settings;
        }

        public static string MakeKey(string pluginId, string widgetId)
        {
            return (pluginId ?? string.Empty) + "/" + (widgetId ?? string.Empty);
        }

        public static bool IsValidSize(string size)
        {
            return string.Equals(size, "sm", StringComparison.Ordinal)
                || string.Equals(size, "md", StringComparison.Ordinal)
                || string.Equals(size, "lg", StringComparison.Ordinal);
        }

        public HomeWidgetLayoutSnapshot Load()
        {
            var order = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var sizes = new Dictionary<string, string>(StringComparer.Ordinal);

            JNode root = _settings.GetNode(SettingKey);
            if (root == null || root.Type != JNodeType.Object)
            {
                return new HomeWidgetLayoutSnapshot(order, sizes);
            }

            JNode orderNode = root["order"];
            if (orderNode != null && orderNode.Type == JNodeType.Array)
            {
                for (int i = 0; i < orderNode.Count; i++)
                {
                    JNode item = orderNode.Get(i);
                    if (item != null && item.Type == JNodeType.String)
                    {
                        string key = item.AsString();
                        if (!string.IsNullOrWhiteSpace(key) && seen.Add(key))
                        {
                            order.Add(key);
                        }
                    }
                }
            }

            JNode sizesNode = root["sizes"];
            if (sizesNode != null && sizesNode.Type == JNodeType.Object)
            {
                foreach (KeyValuePair<string, JNode> pair in sizesNode.Properties())
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null || pair.Value.Type != JNodeType.String)
                    {
                        continue;
                    }

                    string value = pair.Value.AsString();
                    if (IsValidSize(value))
                    {
                        sizes[pair.Key] = value;
                    }
                }
            }

            return new HomeWidgetLayoutSnapshot(order, sizes);
        }

        public void Save(HomeWidgetLayoutSnapshot snapshot)
        {
            if (snapshot == null)
            {
                Reset();
                return;
            }

            JNode orderNode = JNode.CreateArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (snapshot.Order != null)
            {
                for (int i = 0; i < snapshot.Order.Count; i++)
                {
                    string key = snapshot.Order[i];
                    if (!string.IsNullOrWhiteSpace(key) && seen.Add(key))
                    {
                        orderNode.Add(JNode.CreateString(key));
                    }
                }
            }

            JNode sizesNode = JNode.CreateObject();
            if (snapshot.Sizes != null)
            {
                foreach (KeyValuePair<string, string> pair in snapshot.Sizes)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Key) && IsValidSize(pair.Value))
                    {
                        sizesNode[pair.Key] = JNode.CreateString(pair.Value);
                    }
                }
            }

            if (orderNode.Count == 0 && sizesNode.Count == 0)
            {
                Reset();
                return;
            }

            JNode root = JNode.CreateObject();
            root["order"] = orderNode;
            root["sizes"] = sizesNode;
            _settings.SetNode(SettingKey, root);
        }

        public void Reset()
        {
            _settings.Remove(SettingKey);
        }
    }
}
