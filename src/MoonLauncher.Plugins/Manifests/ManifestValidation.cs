using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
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

        public static int CompareSemVerCore(string left, string right)
        {
            int[] leftParts = ParseSemVerCore(left);
            int[] rightParts = ParseSemVerCore(right);
            for (int i = 0; i < 3; i++)
            {
                if (leftParts[i] != rightParts[i])
                {
                    return leftParts[i].CompareTo(rightParts[i]);
                }
            }

            return 0;
        }

        private static int[] ParseSemVerCore(string value)
        {
            Match match = SemanticVersion.Match(value ?? string.Empty);
            if (!match.Success)
            {
                throw new PluginManifestException("invalid semantic version: " + value);
            }

            return new[]
            {
                int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
            };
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
                || (!value.EndsWith(".wasm", StringComparison.OrdinalIgnoreCase)
                    && !value.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new PluginManifestException("entry must be a WASM or DLL file name in the plugin directory");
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

        public static List<string> Hosts(JNode node, string path)
        {
            var result = new List<string>();
            if (node == null)
            {
                return result;
            }

            ManifestJson.Array(node, path);
            if (node.Count > 32)
            {
                throw new PluginManifestException(path + " contains too many hosts");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < node.Count; i++)
            {
                string itemPath = path + "[" + i + "]";
                string host = ExactHost(ManifestJson.String(node.Get(i), itemPath, 253), itemPath);
                if (!seen.Add(host))
                {
                    throw new PluginManifestException(itemPath + " duplicates host " + host);
                }

                result.Add(host);
            }

            return result;
        }

        public static string ExactHost(string value, string path)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('*') >= 0 || value.IndexOf(':') >= 0
                || value.IndexOf('/') >= 0 || value.IndexOf('\\') >= 0)
            {
                throw new PluginManifestException(path + " must be an exact lowercase DNS hostname");
            }

            IPAddress parsedIp;
            if (IPAddress.TryParse(value, out parsedIp))
            {
                throw new PluginManifestException(path + " cannot be an IP address literal");
            }

            string[] labels = value.Split('.');
            if (labels.Length < 2)
            {
                throw new PluginManifestException(path + " must be a DNS hostname with at least two labels");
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
                        throw new PluginManifestException(path + " must be a lowercase DNS hostname");
                    }
                }
            }

            return value;
        }

        public static Uri HttpsUrl(string value, string path)
        {
            Uri uri;
            if (string.IsNullOrEmpty(value) || value.Length > 2048
                || !Uri.TryCreate(value, UriKind.Absolute, out uri)
                || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                || uri.Port != 443
                || !string.IsNullOrEmpty(uri.UserInfo)
                || !string.IsNullOrEmpty(uri.Fragment)
                || string.IsNullOrEmpty(uri.Host))
            {
                throw new PluginManifestException(path + " must be an absolute HTTPS URL on port 443 without user info or fragment");
            }

            return uri;
        }

        public static List<WidgetPermission> Permissions(JNode node, string path)
        {
            var result = new List<WidgetPermission>();
            if (node == null)
            {
                return result;
            }

            ManifestJson.Array(node, path);
            if (node.Count > 32)
            {
                throw new PluginManifestException(path + " contains too many permissions");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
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
    }
}
