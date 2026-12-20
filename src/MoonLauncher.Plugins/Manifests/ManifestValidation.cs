using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.Manifests
{
    internal static class ManifestValidation
    {
        private static readonly Regex Identifier = new Regex("^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant);
        private static readonly Regex Key = new Regex("^[a-z][a-z0-9-]*(?:\\.[a-z][a-z0-9-]*)*$", RegexOptions.CultureInvariant);
        private static readonly Regex LocaleKeyPattern = new Regex("^[a-z][a-zA-Z0-9-]*(?:\\.[a-z][a-zA-Z0-9-]*)*$", RegexOptions.CultureInvariant);
        private static readonly Regex SemanticVersion = new Regex(
            "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*)?(?:\\+[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*)?$",
            RegexOptions.CultureInvariant);
        private static readonly Regex Sha256 = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

        public static string Id(string value, string path)
        {
            if (!Identifier.IsMatch(value) || value.Length > 64)
            {
                throw new PluginManifestException(path + " must be a lowercase plugin identifier");
            }

            return value;
        }

        public static string KeyName(string value, string path)
        {
            if (!Key.IsMatch(value) || value.Length > 128)
            {
                throw new PluginManifestException(path + " must be a dotted lowercase key");
            }

            return value;
        }

        public static string LocaleKey(string value, string path)
        {
            if (!LocaleKeyPattern.IsMatch(value) || value.Length > 128)
            {
                throw new PluginManifestException(path + " must be a lowercase-led dotted locale key");
            }

            return value;
        }

        public static string Version(string value, string path)
        {
            if (!SemanticVersion.IsMatch(value) || value.Length > 64)
            {
                throw new PluginManifestException(path + " must be a semantic version");
            }

            return value;
        }

        public static string Hash(string value, string path)
        {
            if (!Sha256.IsMatch(value))
            {
                throw new PluginManifestException(path + " must be a lowercase SHA-256 hash");
            }

            return value;
        }

        public static string Entry(string value)
        {
            if (Path.IsPathRooted(value) || value.IndexOf('/') >= 0 || value.IndexOf('\\') >= 0
                || value.IndexOf("..", StringComparison.Ordinal) >= 0
                || !value.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new PluginManifestException("entry must be a DLL file name in the plugin directory");
            }

            return value;
        }

        public static string Culture(string value)
        {
            try
            {
                var culture = CultureInfo.GetCultureInfo(value);
                if (culture == CultureInfo.InvariantCulture || culture.Name.Length == 0
                    || !string.Equals(culture.Name, value, StringComparison.OrdinalIgnoreCase))
                {
                    throw new PluginManifestException("locale culture is invalid");
                }
            }
            catch (CultureNotFoundException ex)
            {
                throw new PluginManifestException("locale culture is invalid", ex);
            }

            return value;
        }

        public static System.Collections.Generic.List<WidgetPermission> Permissions(JNode node, string path)
        {
            var result = new System.Collections.Generic.List<WidgetPermission>();
            if (node == null)
            {
                return result;
            }

            ManifestJson.Array(node, path);
            if (node.Count > 32)
            {
                throw new PluginManifestException(path + " contains too many permissions");
            }

            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < node.Count; i++)
            {
                JNode item = node.Get(i);
                string itemPath = path + "[" + i + "]";
                ManifestJson.Fields(item, itemPath, new[] { "type", "domain" }, new string[0]);
                if (ManifestJson.String(item["type"], itemPath + ".type", 16) != "network")
                {
                    throw new PluginManifestException(itemPath + ".type is not supported");
                }

                string domain = Domain(ManifestJson.String(item["domain"], itemPath + ".domain", 253), itemPath + ".domain");
                if (!seen.Add(domain))
                {
                    throw new PluginManifestException(itemPath + " duplicates network domain " + domain);
                }

                result.Add(new WidgetPermission("network", domain));
            }

            return result;
        }

        public static string Domain(string value, string path)
        {
            string candidate = value.StartsWith("*.", StringComparison.Ordinal) ? value.Substring(2) : value;
            string[] labels = candidate.Split('.');
            if (labels.Length < 2)
            {
                throw new PluginManifestException(path + " must be a DNS domain name");
            }

            foreach (string label in labels)
            {
                if (label.Length == 0 || label.Length > 63 || label[0] == '-' || label[label.Length - 1] == '-')
                {
                    throw new PluginManifestException(path + " contains an invalid DNS label");
                }

                for (int i = 0; i < label.Length; i++)
                {
                    char c = label[i];
                    if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'))
                    {
                        throw new PluginManifestException(path + " must be a lowercase DNS domain name");
                    }
                }
            }

            return value;
        }

        public static Uri MirrorUri(string value, string path)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
                || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query)
                || !string.IsNullOrEmpty(uri.Fragment) || !uri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal))
            {
                throw new PluginManifestException(path + " must be an absolute HTTP URI prefix ending in /");
            }

            return uri;
        }
    }
}
