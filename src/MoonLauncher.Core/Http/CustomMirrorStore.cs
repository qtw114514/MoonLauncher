using System;
using System.Collections.Generic;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Http
{
    public sealed class CustomMirror
    {
        private bool _enabled = true;

        public string Name { get; set; }

        public string Url { get; set; }

        public bool Enabled
        {
            get { return _enabled; }
            set { _enabled = value; }
        }
    }

    // 用户在设置里追加的下载镜像；只影响下载线路，文件校验不变
    public static class CustomMirrorStore
    {
        public const string SettingsKey = "mirrors.custom";

        public static IList<CustomMirror> Read(MoonLauncher.Core.Settings.Settings settings)
        {
            var result = new List<CustomMirror>();
            if (settings == null)
            {
                return result;
            }

            JNode node = settings.GetNode(SettingsKey);
            if (node == null || node.Type != JNodeType.Array)
            {
                return result;
            }

            for (int i = 0; i < node.Count; i++)
            {
                JNode entry = node.Get(i);
                if (entry == null || entry.Type != JNodeType.Object)
                {
                    continue;
                }

                string url = entry["url"] == null ? string.Empty : entry["url"].AsString();
                if (string.IsNullOrEmpty(url))
                {
                    continue;
                }

                var mirror = new CustomMirror
                {
                    Name = entry["name"] == null ? string.Empty : entry["name"].AsString(),
                    Url = url,
                };
                if (entry["enabled"] != null)
                {
                    mirror.Enabled = entry["enabled"].AsBool();
                }

                result.Add(mirror);
            }

            return result;
        }

        public static void Save(MoonLauncher.Core.Settings.Settings settings, IList<CustomMirror> mirrors)
        {
            if (settings == null)
            {
                return;
            }

            JNode array = JNode.CreateArray();
            if (mirrors != null)
            {
                for (int i = 0; i < mirrors.Count; i++)
                {
                    CustomMirror mirror = mirrors[i];
                    if (mirror == null || string.IsNullOrWhiteSpace(mirror.Url))
                    {
                        continue;
                    }

                    JNode entry = JNode.CreateObject();
                    entry["name"] = JNode.CreateString(mirror.Name ?? string.Empty);
                    entry["url"] = JNode.CreateString(mirror.Url.Trim());
                    entry["enabled"] = JNode.CreateBool(mirror.Enabled);
                    array.Add(entry);
                }
            }

            settings.SetNode(SettingsKey, array);
        }

        public static IList<string> Urls(MoonLauncher.Core.Settings.Settings settings)
        {
            var urls = new List<string>();
            IList<CustomMirror> mirrors = Read(settings);
            for (int i = 0; i < mirrors.Count; i++)
            {
                if (!mirrors[i].Enabled)
                {
                    continue;
                }

                string url = mirrors[i].Url;
                if (!string.IsNullOrWhiteSpace(url))
                {
                    urls.Add(url.Trim().TrimEnd('/'));
                }
            }

            return urls;
        }
    }
}
