using System;
using System.Collections.Generic;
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
                L0Primitive primitive = ParsePrimitive(array.Get(i), "manifest.primitives[" + i + "]");
                string identity = PrimitiveIdentity(primitive);
                if (!identities.Add(identity))
                {
                    throw new PluginManifestException("duplicate primitive " + identity);
                }

                primitives.Add(primitive);
            }

            return new L0PluginManifest(id, version, primitives, ManifestValidation.Permissions(root["permissions"], "manifest.permissions"));
        }

        private static L0Primitive ParsePrimitive(JNode node, string path)
        {
            ManifestJson.Object(node, path);
            string type = ManifestJson.String(node["type"], path + ".type", 16);
            switch (type)
            {
                case "command": return ParseCommand(node, path);
                case "setting": return ParseSetting(node, path);
                case "mirror": return ParseMirror(node, path);
                case "locale": return ParseLocale(node, path);
                case "widget": return ParseWidget(node, path);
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

        private static L0Primitive ParseWidget(JNode node, string path)
        {
            ManifestJson.Fields(node, path, new[] { "type", "id", "title" }, new[] { "description", "icon" });
            string id = ManifestValidation.Id(ManifestJson.String(node["id"], path + ".id", 64), path + ".id");
            string title = ManifestJson.String(node["title"], path + ".title", 256);
            string description = node["description"] == null
                ? string.Empty
                : ManifestJson.String(node["description"], path + ".description", 1024);
            string icon = node["icon"] == null
                ? string.Empty
                : ManifestValidation.KeyName(ManifestJson.String(node["icon"], path + ".icon", 128), path + ".icon");
            return new L0WidgetPrimitive(id, title, description, icon);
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
                string key = ManifestValidation.KeyName(pair.Key, path + ".entries key");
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
