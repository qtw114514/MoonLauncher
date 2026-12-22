using System;
using System.Collections.Generic;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.Manifests
{
    public static class L0ManifestParser
    {
        public static L0PluginManifest Parse(string json)
        {
            JNode root = ManifestJson.Object(ManifestJson.Parse(json), "manifest");
            ManifestJson.Fields(root, "manifest",
                new[] { "schema", "id", "version", "kind", "primitives" }, new[] { "permissions" });
            if (ManifestJson.Integer(root["schema"], "manifest.schema") != 1
                || ManifestJson.String(root["kind"], "manifest.kind", 8) != "l0")
            {
                throw new PluginManifestException("unsupported L0 manifest schema or kind");
            }

            return ParseBody(root, "l0");
        }

        public static L0PluginManifest ParseDeclarative(string json)
        {
            JNode root = ManifestJson.Object(ManifestJson.Parse(json), "manifest");
            ManifestJson.Fields(root, "manifest",
                new[] { "schema", "id", "version", "kind", "primitives" },
                new[] { "permissions", "minHostVersion", "name", "description" });
            if (ManifestJson.Integer(root["schema"], "manifest.schema") != 1)
            {
                throw new PluginManifestException("unsupported declarative manifest schema");
            }

            string kind = ManifestJson.String(root["kind"], "manifest.kind", 8);
            if (kind != "l0" && kind != "l1")
            {
                throw new PluginManifestException("manifest.kind must be l0 or l1");
            }

            if (root["minHostVersion"] != null)
            {
                ManifestValidation.Version(ManifestJson.String(root["minHostVersion"], "manifest.minHostVersion", 64), "manifest.minHostVersion");
            }

            if (root["name"] != null)
            {
                ManifestJson.String(root["name"], "manifest.name", 256);
            }

            if (root["description"] != null)
            {
                ManifestJson.String(root["description"], "manifest.description", 1024);
            }

            return ParseBody(root, kind);
        }

        private static L0PluginManifest ParseBody(JNode root, string kind)
        {
            string id = ManifestValidation.Id(ManifestJson.String(root["id"], "manifest.id", 64), "manifest.id");
            string version = ManifestValidation.Version(ManifestJson.String(root["version"], "manifest.version", 64), "manifest.version");
            JNode array = ManifestJson.Array(root["primitives"], "manifest.primitives");
            if (array.Count > 256)
            {
                throw new PluginManifestException("manifest contains too many primitives");
            }

            var primitives = new List<L0Primitive>();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < array.Count; i++)
            {
                L0Primitive primitive = ParsePrimitive(array.Get(i), "manifest.primitives[" + i + "]", kind);
                string identity = PrimitiveIdentity(primitive);
                if (!identities.Add(identity))
                {
                    throw new PluginManifestException("duplicate primitive " + identity);
                }

                primitives.Add(primitive);
            }

            return new L0PluginManifest(id, version, primitives,
                ManifestValidation.Permissions(root["permissions"], "manifest.permissions"), kind);
        }

        private static L0Primitive ParsePrimitive(JNode node, string path, string kind)
        {
            ManifestJson.Object(node, path);
            string type = ManifestJson.String(node["type"], path + ".type", 16);
            switch (type)
            {
                case "command": return ParseCommand(node, path);
                case "setting": return ParseSetting(node, path);
                case "mirror": return ParseMirror(node, path);
                case "locale": return ParseLocale(node, path);
                case "widget": return ParseWidgetDefinition(node, path, kind);
                default: throw new PluginManifestException(path + " has an unsupported primitive type");
            }
        }

        private static L0Primitive ParseCommand(JNode node, string path)
        {
            ManifestJson.Fields(node, path, new[] { "type", "id", "title", "action" }, new string[0]);
            string id = ManifestValidation.KeyName(ManifestJson.String(node["id"], path + ".id", 128), path + ".id");
            string title = ManifestJson.String(node["title"], path + ".title", 256);
            string action = ManifestValidation.KeyName(ManifestJson.String(node["action"], path + ".action", 128), path + ".action");
            return new L0CommandPrimitive(id, title, action);
        }

        private static L0Primitive ParseSetting(JNode node, string path)
        {
            ManifestJson.Fields(node, path, new[] { "type", "key", "title", "valueType", "default" }, new string[0]);
            string key = ManifestValidation.KeyName(ManifestJson.String(node["key"], path + ".key", 128), path + ".key");
            string title = ManifestJson.String(node["title"], path + ".title", 256);
            string typeName = ManifestJson.String(node["valueType"], path + ".valueType", 16);
            L0SettingValueType type;
            switch (typeName)
            {
                case "string": type = L0SettingValueType.String; break;
                case "boolean": type = L0SettingValueType.Boolean; break;
                case "number": type = L0SettingValueType.Number; break;
                case "integer": type = L0SettingValueType.Integer; break;
                default: throw new PluginManifestException(path + ".valueType is invalid");
            }

            object value = SettingValue(node["default"], type, path + ".default");
            return new L0SettingPrimitive(key, title, type, value);
        }

        private static L0Primitive ParseMirror(JNode node, string path)
        {
            ManifestJson.Fields(node, path, new[] { "type", "id", "sourcePrefix", "targetPrefix" }, new string[0]);
            string id = ManifestValidation.KeyName(ManifestJson.String(node["id"], path + ".id", 128), path + ".id");
            Uri source = ManifestValidation.MirrorUri(ManifestJson.String(node["sourcePrefix"], path + ".sourcePrefix", 2048), path + ".sourcePrefix");
            Uri target = ManifestValidation.MirrorUri(ManifestJson.String(node["targetPrefix"], path + ".targetPrefix", 2048), path + ".targetPrefix");
            return new L0MirrorPrimitive(id, source, target);
        }

        internal static L0WidgetPrimitive ParseWidgetDefinition(JNode node, string path, string kind)
        {
            ManifestJson.Fields(node, path, new[] { "type", "id" },
                new[] { "title", "description", "icon", "slot", "cacheSeconds", "slots", "actions", "layout", "tokens", "pageKey", "position", "width", "height" });
            if (ManifestJson.String(node["type"], path + ".type", 16) != "widget")
            {
                throw new PluginManifestException(path + ".type must be widget");
            }

            string id = ManifestValidation.Id(ManifestJson.String(node["id"], path + ".id", 64), path + ".id");
            string title = node["title"] == null ? string.Empty : ManifestJson.String(node["title"], path + ".title", 256);
            string description = node["description"] == null
                ? string.Empty
                : ManifestJson.String(node["description"], path + ".description", 1024);
            string icon = node["icon"] == null
                ? string.Empty
                : ManifestValidation.KeyName(ManifestJson.String(node["icon"], path + ".icon", 128), path + ".icon");
            var primitive = new L0WidgetPrimitive(id, title, description, icon);
            if (node["slot"] != null || node["layout"] != null || node["position"] != null
                || node["width"] != null || node["height"] != null)
            {
                primitive.Contribution = ParseContribution(node, path, kind);
            }

            return primitive;
        }

        private static WidgetContributionDefinition ParseContribution(JNode node, string path, string kind)
        {
            string slot = node["slot"] == null
                ? "home.right"
                : ManifestJson.String(node["slot"], path + ".slot", 64);
            if (slot != "home.right")
            {
                if (slot != "nav.items" && slot != "app.page" && slot != "theme.tokens"
                    && slot != "app.background" && slot != "settings.section")
                {
                    throw new PluginManifestException(path + ".slot is not supported");
                }

                if (kind != "l1")
                {
                    throw new PluginManifestException(path + ".slot requires an L1 manifest");
                }
            }

            int cacheSeconds = node["cacheSeconds"] == null ? 1800 : ManifestJson.Integer(node["cacheSeconds"], path + ".cacheSeconds");
            if (cacheSeconds < 0 || cacheSeconds > 86400)
            {
                throw new PluginManifestException(path + ".cacheSeconds is out of range");
            }

            string position = node["position"] == null
                ? "auto"
                : ManifestJson.String(node["position"], path + ".position", 32);
            if (position != "auto" && position != "top-left" && position != "top-right"
                && position != "bottom-left" && position != "bottom-right")
            {
                throw new PluginManifestException(path + ".position is not supported");
            }

            int width = node["width"] == null ? 0 : ManifestJson.Integer(node["width"], path + ".width");
            if (width < 0 || width > 1200)
            {
                throw new PluginManifestException(path + ".width is out of range");
            }

            int height = node["height"] == null ? 0 : ManifestJson.Integer(node["height"], path + ".height");
            if (height < 0 || height > 900)
            {
                throw new PluginManifestException(path + ".height is out of range");
            }

            var contribution = new WidgetContributionDefinition
            {
                Slot = slot,
                Position = position,
                Width = width,
                Height = height,
                CacheSeconds = cacheSeconds,
                Defaults = ParseDefaults(node["slots"], path + ".slots"),
                StartupActions = ParseStartupActions(node["actions"], path + ".actions"),
                Tokens = ParseTokens(node["tokens"], path + ".tokens"),
                Layout = node["layout"] == null ? null : ParseLayoutNode(node["layout"], path + ".layout", 0),
                PageKey = node["pageKey"] == null ? null : ManifestJson.String(node["pageKey"], path + ".pageKey", 128)
            };
            return contribution;
        }

        private static IDictionary<string, string> ParseDefaults(JNode node, string path)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (node == null)
            {
                return result;
            }

            ManifestJson.Object(node, path);
            if (node.Count > 256)
            {
                throw new PluginManifestException(path + " contains too many entries");
            }

            foreach (var pair in node.Properties())
            {
                string key = ManifestValidation.KeyName(pair.Key, path + " key");
                string itemPath = path + "." + key;
                ManifestJson.Fields(pair.Value, itemPath, new[] { "type" }, new[] { "default" });
                string type = ManifestJson.String(pair.Value["type"], itemPath + ".type", 16);
                if (type != "text" && type != "image" && type != "url")
                {
                    throw new PluginManifestException(itemPath + ".type is invalid");
                }

                if (pair.Value["default"] != null)
                {
                    result[key] = Text(pair.Value["default"], itemPath + ".default", 8192, true);
                }
            }

            return result;
        }

        private static IList<WidgetFetchActionDefinition> ParseStartupActions(JNode node, string path)
        {
            var result = new List<WidgetFetchActionDefinition>();
            if (node == null)
            {
                return result;
            }

            ManifestJson.Fields(node, path, new string[0], new[] { "startup" });
            if (node["startup"] == null)
            {
                return result;
            }

            JNode array = ManifestJson.Array(node["startup"], path + ".startup");
            if (array.Count > 32)
            {
                throw new PluginManifestException(path + ".startup contains too many actions");
            }

            for (int i = 0; i < array.Count; i++)
            {
                string itemPath = path + ".startup[" + i + "]";
                JNode item = array.Get(i);
                ManifestJson.Fields(item, itemPath, new[] { "type", "url", "extract" }, new string[0]);
                string type = ManifestJson.String(item["type"], itemPath + ".type", 32);
                if (type != "fetchJson")
                {
                    throw new PluginManifestException(itemPath + ".type must be fetchJson");
                }

                string url = HttpUrl(item["url"], itemPath + ".url");
                IDictionary<string, string> paths = ParseExtract(item["extract"], itemPath + ".extract");
                result.Add(new WidgetFetchActionDefinition { Type = type, Url = url, Extract = paths });
            }

            return result;
        }

        private static IDictionary<string, string> ParseTokens(JNode node, string path)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (node == null)
            {
                return result;
            }

            ManifestJson.Object(node, path);
            if (node.Count > 256)
            {
                throw new PluginManifestException(path + " contains too many entries");
            }

            foreach (var pair in node.Properties())
            {
                if (!ValidTokenName(pair.Key))
                {
                    throw new PluginManifestException(path + " has an invalid token name");
                }

                string value = Text(pair.Value, path + "." + pair.Key, 64, false);
                if (!ValidColor(value) && !Alphanumeric(value))
                {
                    throw new PluginManifestException(path + "." + pair.Key + " must be a color or short alphanumeric value");
                }

                result[pair.Key] = value;
            }

            return result;
        }

        private static WidgetLayoutNodeDefinition ParseLayoutNode(JNode node, string path, int depth)
        {
            if (depth > 32)
            {
                throw new PluginManifestException(path + " exceeds layout depth limit");
            }

            ManifestJson.Object(node, path);
            string type = ManifestJson.String(node["type"], path + ".type", 16);
            switch (type)
            {
                case "box":
                {
                    ManifestJson.Fields(node, path, new[] { "type" }, new[] { "backgroundImage", "overlay", "padding", "child" });
                    string background = node["backgroundImage"] == null ? null : Text(node["backgroundImage"], path + ".backgroundImage", 2048, false);
                    if (node["child"] == null && background == null)
                    {
                        throw new PluginManifestException(path + ".child is required without backgroundImage");
                    }

                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        BackgroundImage = background,
                        Overlay = node["overlay"] == null ? null : Text(node["overlay"], path + ".overlay", 128, true),
                        Padding = node["padding"] == null ? null : Text(node["padding"], path + ".padding", 64, true),
                        Child = node["child"] == null ? null : ParseLayoutNode(node["child"], path + ".child", depth + 1),
                        Children = new List<WidgetLayoutNodeDefinition>()
                    };
                }
                case "stack":
                {
                    ManifestJson.Fields(node, path, new[] { "type" }, new[] { "direction", "spacing", "children" });
                    string direction = node["direction"] == null ? null : ManifestJson.String(node["direction"], path + ".direction", 16);
                    if (direction != null && direction != "vertical" && direction != "horizontal")
                    {
                        throw new PluginManifestException(path + ".direction is invalid");
                    }

                    var children = new List<WidgetLayoutNodeDefinition>();
                    if (node["children"] != null)
                    {
                        JNode array = ManifestJson.Array(node["children"], path + ".children");
                        if (array.Count == 0 || array.Count > 256)
                        {
                            throw new PluginManifestException(path + ".children has an invalid size");
                        }

                        for (int i = 0; i < array.Count; i++)
                        {
                            children.Add(ParseLayoutNode(array.Get(i), path + ".children[" + i + "]", depth + 1));
                        }
                    }

                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Direction = direction,
                        Spacing = node["spacing"] == null ? null : Text(node["spacing"], path + ".spacing", 64, true),
                        Children = children
                    };
                }
                case "text":
                {
                    ManifestJson.Fields(node, path, new[] { "type" }, new[] { "content", "role", "maxLines" });
                    int maxLines = node["maxLines"] == null ? 0 : ManifestJson.Integer(node["maxLines"], path + ".maxLines");
                    if (maxLines < 0 || maxLines > 20)
                    {
                        throw new PluginManifestException(path + ".maxLines is out of range");
                    }

                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Content = node["content"] == null ? string.Empty : Text(node["content"], path + ".content", 8192, true),
                        Role = node["role"] == null ? null : Text(node["role"], path + ".role", 64, false),
                        MaxLines = maxLines,
                        Children = new List<WidgetLayoutNodeDefinition>()
                    };
                }
                case "button":
                {
                    ManifestJson.Fields(node, path, new[] { "type" }, new[] { "label", "style", "action" });
                    WidgetActionDefinition action = null;
                    if (node["action"] != null)
                    {
                        JNode actionNode = node["action"];
                        ManifestJson.Object(actionNode, path + ".action");
                        string actionType = ManifestJson.String(actionNode["type"], path + ".action.type", 32);
                        if (actionType == "openUrl")
                        {
                            ManifestJson.Fields(actionNode, path + ".action", new[] { "type", "url" }, new string[0]);
                            string url = Text(actionNode["url"], path + ".action.url", 2048, false);
                            Uri actionUri;
                            if (!url.StartsWith("%", StringComparison.Ordinal)
                                && Uri.TryCreate(url, UriKind.Absolute, out actionUri)
                                && actionUri.Scheme != Uri.UriSchemeHttp && actionUri.Scheme != Uri.UriSchemeHttps)
                            {
                                throw new PluginManifestException(path + ".action.url must use HTTP or HTTPS");
                            }

                            action = new WidgetActionDefinition { Type = actionType, Url = url };
                        }
                        else if (actionType == "invokeWidget")
                        {
                            ManifestJson.Fields(actionNode, path + ".action", new[] { "type", "method" }, new[] { "args", "extract" });
                            string method = ManifestJson.String(actionNode["method"], path + ".action.method", 64);
                            if (!ValidMethodName(method))
                            {
                                throw new PluginManifestException(path + ".action.method contains invalid characters");
                            }

                            string args = ParseActionArgs(actionNode["args"], path + ".action.args");
                            IDictionary<string, string> extract = actionNode["extract"] == null
                                ? null
                                : ParseExtract(actionNode["extract"], path + ".action.extract");
                            action = new WidgetActionDefinition
                            {
                                Type = actionType,
                                Method = method,
                                Args = args,
                                Extract = extract
                            };
                        }
                        else
                        {
                            throw new PluginManifestException(path + ".action.type must be openUrl or invokeWidget");
                        }
                    }

                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Label = node["label"] == null ? string.Empty : Text(node["label"], path + ".label", 1024, true),
                        Style = node["style"] == null ? null : Text(node["style"], path + ".style", 64, true),
                        Action = action,
                        Children = new List<WidgetLayoutNodeDefinition>()
                    };
                }
                default:
                    throw new PluginManifestException(path + ".type is an unsupported layout node");
            }
        }

        private static IDictionary<string, string> ParseExtract(JNode node, string path)
        {
            JNode extract = ManifestJson.Object(node, path);
            if (extract.Count == 0 || extract.Count > 256)
            {
                throw new PluginManifestException(path + " has an invalid size");
            }

            var paths = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in extract.Properties())
            {
                paths[pair.Key] = Text(pair.Value, path + "." + pair.Key, 512, false);
            }

            return paths;
        }

        private static string ParseActionArgs(JNode node, string path)
        {
            if (node == null)
            {
                return "{}";
            }

            string text;
            if (node.Type == JNodeType.String)
            {
                text = ManifestJson.String(node, path, 8192);
            }
            else
            {
                text = node.Serialize();
                if (text.Length == 0 || text.Length > 8192)
                {
                    throw new PluginManifestException(path + " has an invalid length");
                }
            }

            ManifestJson.Parse(text);
            return text;
        }

        private static bool ValidMethodName(string value)
        {
            foreach (char c in value)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '.' || c == '-' || c == '_';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        private static string Text(JNode node, string path, int maximumLength, bool allowEmpty)
        {
            if (allowEmpty && node != null && node.Type == JNodeType.String && node.AsString().Length == 0)
            {
                return string.Empty;
            }

            return ManifestJson.String(node, path, maximumLength);
        }

        private static string HttpUrl(JNode node, string path)
        {
            string value = Text(node, path, 2048, false);
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new PluginManifestException(path + " must be an absolute HTTP or HTTPS URL");
            }

            return value;
        }

        private static bool ValidTokenName(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64)
            {
                return false;
            }

            bool prefixed = value.StartsWith("Brush.", StringComparison.Ordinal) || value.StartsWith("Color.", StringComparison.Ordinal);
            if (prefixed && value.Length <= 6)
            {
                return false;
            }

            foreach (char c in value)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '.' || c == '-' || c == '_';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ValidColor(string value)
        {
            if (value.Length != 4 && value.Length != 7 && value.Length != 9)
            {
                return false;
            }

            if (value[0] != '#')
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                char c = value[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Alphanumeric(string value)
        {
            if (value.Length == 0 || value.Length > 32)
            {
                return false;
            }

            foreach (char c in value)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
                {
                    return false;
                }
            }

            return true;
        }

        private static L0Primitive ParseLocale(JNode node, string path)
        {
            ManifestJson.Fields(node, path, new[] { "type", "culture", "entries" }, new string[0]);
            string culture = ManifestValidation.Culture(ManifestJson.String(node["culture"], path + ".culture", 32));
            JNode entries = ManifestJson.Object(node["entries"], path + ".entries");
            if (entries.Count == 0 || entries.Count > 4096)
            {
                throw new PluginManifestException(path + ".entries has an invalid size");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in entries.Properties())
            {
                string key = ManifestValidation.LocaleKey(pair.Key, path + ".entries key");
                values.Add(key, ManifestJson.String(pair.Value, path + ".entries." + key, 8192));
            }

            return new L0LocalePrimitive(culture, values);
        }

        private static object SettingValue(JNode node, L0SettingValueType type, string path)
        {
            if (node == null)
            {
                throw new PluginManifestException(path + " is required");
            }

            switch (type)
            {
                case L0SettingValueType.String:
                    return ManifestJson.String(node, path, 8192);
                case L0SettingValueType.Boolean:
                    if (node.Type != JNodeType.Bool)
                    {
                        break;
                    }

                    return node.AsBool();
                case L0SettingValueType.Number:
                case L0SettingValueType.Integer:
                    if (node.Type != JNodeType.Number)
                    {
                        break;
                    }

                    double number = node.AsNumber();
                    if (double.IsNaN(number) || double.IsInfinity(number) || Math.Abs(number) > 9007199254740991d)
                    {
                        throw new PluginManifestException(path + " is outside the safe JSON number range");
                    }

                    if (type == L0SettingValueType.Integer)
                    {
                        if (number != Math.Floor(number))
                        {
                            throw new PluginManifestException(path + " must be an integer");
                        }

                        return (long)number;
                    }

                    return number;
            }

            throw new PluginManifestException(path + " does not match valueType");
        }

        private static string PrimitiveIdentity(L0Primitive primitive)
        {
            L0LocalePrimitive locale = primitive as L0LocalePrimitive;
            if (locale != null)
            {
                return "locale:" + locale.Culture;
            }

            L0SettingPrimitive setting = primitive as L0SettingPrimitive;
            if (setting != null)
            {
                return "setting:" + setting.Key;
            }

            L0CommandPrimitive command = primitive as L0CommandPrimitive;
            if (command != null)
            {
                return "command:" + command.Id;
            }

            L0WidgetPrimitive widget = primitive as L0WidgetPrimitive;
            if (widget != null)
            {
                return "widget:" + widget.Id;
            }

            return "mirror:" + ((L0MirrorPrimitive)primitive).Id;
        }
    }
}
