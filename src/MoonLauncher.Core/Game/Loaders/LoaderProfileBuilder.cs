using System;
using System.Globalization;
using System.IO;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Game.Loaders
{
    internal static class LoaderProfileBuilder
    {
        internal static bool IsModernModRuntime(string mcVersion)
        {
            return CompareMcVersions(mcVersion, "1.17") >= 0;
        }

        internal static int CompareMcVersions(string left, string right)
        {
            string[] a = SplitVersion(left);
            string[] b = SplitVersion(right);
            int count = Math.Max(a.Length, b.Length);
            for (int i = 0; i < count; i++)
            {
                int x = i < a.Length ? ParsePart(a[i]) : 0;
                int y = i < b.Length ? ParsePart(b[i]) : 0;
                if (x != y)
                {
                    return x.CompareTo(y);
                }
            }

            return 0;
        }

        private static string[] SplitVersion(string value)
        {
            string text = value ?? string.Empty;
            int dash = text.IndexOf('-');
            if (dash >= 0)
            {
                text = text.Substring(0, dash);
            }

            return text.Split('.');
        }

        private static int ParsePart(string part)
        {
            int number;
            return int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? number : 0;
        }

        internal static void AppendTweakClass(JNode json, JNode baseJson, string tweakClassName)
        {
            string tweak = "--tweakClass " + tweakClassName;
            JNode parentArguments = JsonFields.Nav(baseJson, "arguments");
            if (parentArguments != null && parentArguments.Type == JNodeType.Object)
            {
                JNode game = JNode.CreateArray();
                game.Add(JNode.CreateString("--tweakClass"));
                game.Add(JNode.CreateString(tweakClassName));
                JNode arguments = JNode.CreateObject();
                arguments["game"] = game;
                json["arguments"] = arguments;
                return;
            }

            string legacy = JsonFields.String(baseJson, "minecraftArguments");
            json["minecraftArguments"] = JNode.CreateString(
                string.IsNullOrEmpty(legacy) ? tweak : legacy + " " + tweak);
        }

        internal static JNode EmbeddedLibraryNode(string name, string localPath)
        {
            MavenName maven = MavenName.Parse(name);
            var artifact = JNode.CreateObject();
            artifact["path"] = JNode.CreateString(maven.RelativePath);
            artifact["url"] = JNode.CreateString(string.Empty);
            artifact["size"] = JNode.CreateNumber(new FileInfo(localPath).Length);

            var downloads = JNode.CreateObject();
            downloads["artifact"] = artifact;

            var node = JNode.CreateObject();
            node["name"] = JNode.CreateString(name);
            node["downloads"] = downloads;
            return node;
        }
    }
}
