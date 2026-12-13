using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MoonLauncher.Core.Json;
using MoonLauncher.ViewModels.Game;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class VersionSettingsXamlBindingTests
    {
        private static readonly Regex BindingRegex = new Regex(@"\{Binding\s+([^,}\s]+)", RegexOptions.Compiled);
        private static readonly Regex ParentContextRegex = new Regex(@"\$parent\[UserControl\]\.DataContext\.(.+)", RegexOptions.Compiled);
        private static readonly Regex RelativeContextRegex = new Regex(@"DataContext\.(.+),\s*RelativeSource=", RegexOptions.Compiled);

        [Fact]
        public void ChineseAndEnglishLocalizationKeysMatch()
        {
            var assembly = typeof(MoonLauncher.Core.Localization.L).Assembly;
            var zh = ReadKeys(assembly.GetManifestResourceStream("MoonLauncher.Core.Localization.Strings.zh-CN.json"));
            var en = ReadKeys(assembly.GetManifestResourceStream("MoonLauncher.Core.Localization.Strings.en-US.json"));

            Assert.Empty(zh.Except(en, StringComparer.Ordinal));
            Assert.Empty(en.Except(zh, StringComparer.Ordinal));
        }

        [Fact]
        public void AvaloniaAndWpfVersionSettingsBindingsResolveOnViewModel()
        {
            string root = FindRepoRoot();
            string avaloniaXaml = File.ReadAllText(Path.Combine(root, "src", "MoonLauncher.Avalonia", "Views", "VersionSettingsView.axaml"));
            string wpfXaml = File.ReadAllText(Path.Combine(root, "src", "MoonLauncher.Wpf", "Views", "Instance", "VersionSettingsView.xaml"));

            AssertBindingsResolve(avaloniaXaml);
            AssertBindingsResolve(wpfXaml);

            string[] requiredBindings =
            {
                "GcTitle", "GcLead", "GcOptions", "GcMode", "GcHint",
                "IsOverviewSection", "IsLaunchSection", "IsModsSection", "IsResourcePacksSection",
                "IsWorldsSection", "IsServersSection", "IsAdvancedSection",
                "IsolationWarning", "DeleteHint", "QuickPlayModeOptions", "LocalContent.RenderersTitle",
            };
            foreach (string xaml in new[] { avaloniaXaml, wpfXaml })
            {
                foreach (string property in requiredBindings)
                {
                    Assert.Contains("{Binding " + property, xaml);
                }

                Assert.DoesNotContain("后续阶段", xaml);
                Assert.DoesNotContain("TODO", xaml);
            }
        }

        private static void AssertBindingsResolve(string xaml)
        {
            var rootType = typeof(VersionSettingsViewModel);
            var unresolved = new List<string>();
            foreach (Match match in BindingRegex.Matches(xaml))
            {
                string raw = match.Groups[1].Value;
                if (raw.StartsWith("Binding", StringComparison.Ordinal) || raw == "Value" || raw == "Label") continue;
                if (raw.StartsWith("$parent", StringComparison.Ordinal))
                {
                    Match parent = ParentContextRegex.Match(raw);
                    if (!parent.Success) continue;
                    raw = parent.Groups[1].Value;
                }
                else if (raw.StartsWith("DataContext.", StringComparison.Ordinal))
                {
                    Match relative = RelativeContextRegex.Match(raw);
                    if (!relative.Success) continue;
                    raw = relative.Groups[1].Value;
                }

                string[] parts = raw.Split('.');
                Type current = rootType;
                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i];
                    int bracket = part.IndexOf('[');
                    if (bracket > 0) part = part.Substring(0, bracket);
                    if (i > 0 && current.IsGenericType)
                    {
                        current = current.GetGenericArguments()[0];
                    }

                    PropertyInfo property = current.GetProperty(part, BindingFlags.Public | BindingFlags.Instance);
                    if (property == null && i == 0 && IsItemProperty(part))
                    {
                        break;
                    }

                    if (property == null)
                    {
                        unresolved.Add(raw + " (missing " + part + " on " + current.Name + ")");
                        break;
                    }

                    current = property.PropertyType;
                }
            }

            Assert.True(unresolved.Count == 0, string.Join("\n", unresolved));
        }

        private static bool IsItemProperty(string name)
        {
            Type[] itemTypes =
            {
                typeof(WorldItemViewModel),
                typeof(ServerItemViewModel),
                typeof(LocalContentItemViewModel),
                typeof(RendererItemViewModel),
            };
            return itemTypes.Any(t => t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance) != null);
        }

        private static HashSet<string> ReadKeys(Stream stream)
        {
            using (stream)
            using (var reader = new StreamReader(stream))
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                Flatten(JNode.Parse(reader.ReadToEnd()), string.Empty, keys);
                return keys;
            }
        }

        private static void Flatten(JNode node, string prefix, HashSet<string> keys)
        {
            foreach (var pair in node.Properties())
            {
                string key = prefix.Length == 0 ? pair.Key : prefix + "." + pair.Key;
                if (pair.Value.Type == JNodeType.Object) Flatten(pair.Value, key, keys);
                else keys.Add(key);
            }
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MoonLauncher.sln")))
            {
                dir = dir.Parent;
            }

            return dir == null ? Directory.GetCurrentDirectory() : dir.FullName;
        }
    }
}
