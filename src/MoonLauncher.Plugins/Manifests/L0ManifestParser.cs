using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.Manifests
{
    public static class L0ManifestParser
    {
        public const int SupportedSchema = 1;
        public const int MaxPrimitives = 256;
        public const int MaxSlots = 64;
        public const int MaxStartupActions = 4;
        public const int MaxLayoutNodes = 32;
        public const int MaxLayoutDepth = 6;
        public const int MaxListItems = 10;
        public const int MinCacheSeconds = 60;
        public const int MaxCacheSeconds = 86400;
        public const int DefaultCacheSeconds = 1800;
        public const int MaxRegexPatternLength = 512;
        public const int RegexTimeoutMilliseconds = 100;

        public static L0PluginManifest Parse(string json)
        {
            JNode root = ManifestJson.Object(ManifestJson.Parse(json), "manifest");
            ManifestJson.Fields(
                root,
                "manifest",
                new[] { "schema", "id", "version", "kind", "primitives" },
                new[] { "name", "author", "description", "minHostVersion", "hosts" });
            if (ManifestJson.Integer(root["schema"], "manifest.schema") != SupportedSchema
                || ManifestJson.String(root["kind"], "manifest.kind", 8) != "l0")
            {
                throw new PluginManifestException("unsupported L0 manifest schema or kind");
            }

            string id = ManifestValidation.Id(ManifestJson.String(root["id"], "manifest.id", 64), "manifest.id");
            string version = ManifestValidation.Version(ManifestJson.String(root["version"], "manifest.version", 64), "manifest.version");
            string name = root["name"] == null ? string.Empty : ManifestJson.String(root["name"], "manifest.name", 256);
            string author = root["author"] == null ? string.Empty : ManifestJson.String(root["author"], "manifest.author", 128);
            string description = root["description"] == null ? string.Empty : ManifestJson.String(root["description"], "manifest.description", 1024);
            string minHostVersion = root["minHostVersion"] == null
                ? string.Empty
                : ManifestValidation.Version(ManifestJson.String(root["minHostVersion"], "manifest.minHostVersion", 64), "manifest.minHostVersion");
            List<string> hosts = ManifestValidation.Hosts(root["hosts"], "manifest.hosts");
            var hostSet = new HashSet<string>(hosts, StringComparer.Ordinal);

            JNode array = ManifestJson.Array(root["primitives"], "manifest.primitives");
            if (array.Count > MaxPrimitives)
            {
                throw new PluginManifestException("manifest contains too many primitives");
            }

            var primitives = new List<L0Primitive>();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < array.Count; i++)
            {
                L0Primitive primitive = ParsePrimitive(array.Get(i), "manifest.primitives[" + i + "]", hostSet);
                string identity = PrimitiveIdentity(primitive);
                if (!identities.Add(identity))
                {
                    throw new PluginManifestException("duplicate primitive " + identity);
                }

                primitives.Add(primitive);
            }

            return new L0PluginManifest(SupportedSchema, id, version, name, author, description, minHostVersion, hosts, primitives);
        }

        private static L0Primitive ParsePrimitive(JNode node, string path, HashSet<string> hosts)
        {
            ManifestJson.Object(node, path);
            string type = ManifestJson.String(node["type"], path + ".type", 16);
            switch (type)
            {
                case "locale": return ParseLocale(node, path);
                case "widget": return ParseWidget(node, path, hosts);
                default: throw new PluginManifestException(path + " has an unsupported primitive type");
            }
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

        private static L0WidgetPrimitive ParseWidget(JNode node, string path, HashSet<string> hosts)
        {
            ManifestJson.Fields(
                node,
                path,
                new[] { "type", "id", "title", "slot" },
                new[] { "description", "icon", "size", "sizes", "cacheSeconds", "slots", "actions", "layout" });

            string id = ManifestValidation.Id(ManifestJson.String(node["id"], path + ".id", 64), path + ".id");
            string title = ManifestJson.String(node["title"], path + ".title", 256);
            string description = node["description"] == null
                ? string.Empty
                : ManifestJson.String(node["description"], path + ".description", 1024);
            string icon = node["icon"] == null
                ? string.Empty
                : ManifestValidation.KeyName(ManifestJson.String(node["icon"], path + ".icon", 128), path + ".icon");
            string slot = ManifestJson.String(node["slot"], path + ".slot", 32);
            if (slot != "home.right")
            {
                throw new PluginManifestException(path + ".slot must be home.right");
            }

            List<string> supportedSizes = ParseSupportedSizes(node["sizes"], path + ".sizes");
            string size;
            if (node["size"] != null)
            {
                size = ValidateEnum(ManifestJson.String(node["size"], path + ".size", 8), path + ".size", "sm", "md", "lg");
                if (supportedSizes != null && !supportedSizes.Contains(size))
                {
                    throw new PluginManifestException(path + ".size must be listed in sizes");
                }
            }
            else
            {
                size = supportedSizes != null ? supportedSizes[0] : "md";
            }

            if (supportedSizes == null)
            {
                supportedSizes = new List<string> { size };
            }

            int cacheSeconds = node["cacheSeconds"] == null
                ? DefaultCacheSeconds
                : ManifestJson.Integer(node["cacheSeconds"], path + ".cacheSeconds");
            if (cacheSeconds < MinCacheSeconds || cacheSeconds > MaxCacheSeconds)
            {
                throw new PluginManifestException(path + ".cacheSeconds must be between 60 and 86400");
            }

            Dictionary<string, WidgetSlotDefinition> slots = ParseSlots(node["slots"], path + ".slots");
            List<WidgetFetchActionDefinition> startupActions = ParseActions(node["actions"], path + ".actions", slots, hosts);
            int nodeCount = 0;
            WidgetLayoutNodeDefinition layout = node["layout"] == null
                ? null
                : ParseLayoutNode(node["layout"], path + ".layout", 1, false, slots, ref nodeCount);

            var contribution = new WidgetContributionDefinition
            {
                Slot = slot,
                Size = size,
                SupportedSizes = supportedSizes,
                CacheSeconds = cacheSeconds,
                Slots = slots,
                StartupActions = startupActions,
                Layout = layout,
            };

            return new L0WidgetPrimitive(id, title, description, icon, contribution);
        }

        private static Dictionary<string, WidgetSlotDefinition> ParseSlots(JNode node, string path)
        {
            var result = new Dictionary<string, WidgetSlotDefinition>(StringComparer.Ordinal);
            if (node == null)
            {
                return result;
            }

            ManifestJson.Object(node, path);
            if (node.Count > MaxSlots)
            {
                throw new PluginManifestException(path + " contains too many slots");
            }

            foreach (var pair in node.Properties())
            {
                string key = ManifestValidation.KeyName(pair.Key, path + " key");
                string itemPath = path + "." + key;
                ManifestJson.Object(pair.Value, itemPath);
                string type = ManifestJson.String(pair.Value["type"], itemPath + ".type", 16);
                switch (type)
                {
                    case "text":
                    {
                        ManifestJson.Fields(pair.Value, itemPath, new[] { "type" }, new[] { "default" });
                        string defaultValue = pair.Value["default"] == null
                            ? string.Empty
                            : Text(pair.Value["default"], itemPath + ".default", 8192, true);
                        result[key] = new WidgetSlotDefinition { Type = type, DefaultValue = defaultValue };
                        break;
                    }
                    case "image":
                    case "url":
                    {
                        ManifestJson.Fields(pair.Value, itemPath, new[] { "type" }, new string[0]);
                        result[key] = new WidgetSlotDefinition { Type = type, DefaultValue = string.Empty };
                        break;
                    }
                    case "list":
                    {
                        ManifestJson.Fields(pair.Value, itemPath, new[] { "type" }, new[] { "maxItems" });
                        int maxItems = pair.Value["maxItems"] == null
                            ? MaxListItems
                            : ManifestJson.Integer(pair.Value["maxItems"], itemPath + ".maxItems");
                        if (maxItems < 1 || maxItems > MaxListItems)
                        {
                            throw new PluginManifestException(itemPath + ".maxItems must be between 1 and 10");
                        }

                        result[key] = new WidgetSlotDefinition { Type = type, MaxItems = maxItems };
                        break;
                    }
                    default:
                        throw new PluginManifestException(itemPath + ".type is invalid");
                }
            }

            return result;
        }

        private static List<WidgetFetchActionDefinition> ParseActions(
            JNode node,
            string path,
            Dictionary<string, WidgetSlotDefinition> slots,
            HashSet<string> hosts)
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
            if (array.Count > MaxStartupActions)
            {
                throw new PluginManifestException(path + ".startup contains too many actions");
            }

            for (int i = 0; i < array.Count; i++)
            {
                string itemPath = path + ".startup[" + i + "]";
                JNode item = array.Get(i);
                ManifestJson.Fields(item, itemPath, new[] { "type", "url", "extract" }, new string[0]);
                string type = ManifestJson.String(item["type"], itemPath + ".type", 32);
                string url = ManifestJson.String(item["url"], itemPath + ".url", 2048);
                Uri uri = ManifestValidation.HttpsUrl(url, itemPath + ".url");
                string host = uri.Host.TrimEnd('.').ToLowerInvariant();
                if (!hosts.Contains(host))
                {
                    throw new PluginManifestException(itemPath + ".url host must be declared in manifest.hosts: " + host);
                }

                JNode extract = ManifestJson.Object(item["extract"], itemPath + ".extract");
                if (extract.Count == 0 || extract.Count > MaxSlots)
                {
                    throw new PluginManifestException(itemPath + ".extract has an invalid size");
                }

                if (type == "fetchJson")
                {
                    result.Add(ParseFetchJson(url, extract, itemPath + ".extract", slots));
                }
                else if (type == "fetchText")
                {
                    result.Add(ParseFetchText(url, extract, itemPath + ".extract", slots));
                }
                else
                {
                    throw new PluginManifestException(itemPath + ".type must be fetchJson or fetchText");
                }
            }

            return result;
        }

        private static WidgetFetchActionDefinition ParseFetchJson(
            string url,
            JNode extract,
            string path,
            Dictionary<string, WidgetSlotDefinition> slots)
        {
            var scalar = new Dictionary<string, string>(StringComparer.Ordinal);
            var lists = new Dictionary<string, WidgetListExtractDefinition>(StringComparer.Ordinal);
            foreach (var pair in extract.Properties())
            {
                string key = ManifestValidation.KeyName(pair.Key, path + " key");
                WidgetSlotDefinition slot;
                if (!slots.TryGetValue(key, out slot))
                {
                    throw new PluginManifestException(path + "." + key + " references an undeclared slot");
                }

                string itemPath = path + "." + key;
                if (slot.Type == "list")
                {
                    ManifestJson.Fields(pair.Value, itemPath, new[] { "path", "fields" }, new[] { "maxItems" });
                    string listPath = ManifestJson.String(pair.Value["path"], itemPath + ".path", 512);
                    int maxItems = pair.Value["maxItems"] == null
                        ? slot.MaxItems
                        : ManifestJson.Integer(pair.Value["maxItems"], itemPath + ".maxItems");
                    if (maxItems < 1 || maxItems > MaxListItems)
                    {
                        throw new PluginManifestException(itemPath + ".maxItems must be between 1 and 10");
                    }

                    JNode fieldsNode = ManifestJson.Object(pair.Value["fields"], itemPath + ".fields");
                    if (fieldsNode.Count == 0 || fieldsNode.Count > 32)
                    {
                        throw new PluginManifestException(itemPath + ".fields has an invalid size");
                    }

                    var fields = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var fieldPair in fieldsNode.Properties())
                    {
                        string fieldKey = ManifestValidation.KeyName(fieldPair.Key, itemPath + ".fields key");
                        fields[fieldKey] = ManifestJson.String(fieldPair.Value, itemPath + ".fields." + fieldKey, 512);
                    }

                    lists[key] = new WidgetListExtractDefinition
                    {
                        Path = listPath,
                        MaxItems = maxItems,
                        Fields = fields,
                    };
                }
                else
                {
                    scalar[key] = ManifestJson.String(pair.Value, itemPath, 512);
                }
            }

            return new WidgetFetchActionDefinition
            {
                Type = "fetchJson",
                Url = url,
                Extract = scalar,
                ListExtract = lists,
                RegexExtract = new Dictionary<string, WidgetRegexExtractDefinition>(StringComparer.Ordinal),
            };
        }

        private static WidgetFetchActionDefinition ParseFetchText(
            string url,
            JNode extract,
            string path,
            Dictionary<string, WidgetSlotDefinition> slots)
        {
            var regexRules = new Dictionary<string, WidgetRegexExtractDefinition>(StringComparer.Ordinal);
            foreach (var pair in extract.Properties())
            {
                string key = ManifestValidation.KeyName(pair.Key, path + " key");
                WidgetSlotDefinition slot;
                if (!slots.TryGetValue(key, out slot))
                {
                    throw new PluginManifestException(path + "." + key + " references an undeclared slot");
                }

                if (slot.Type == "list")
                {
                    throw new PluginManifestException(path + "." + key + " cannot extract a list slot with fetchText");
                }

                string itemPath = path + "." + key;
                ManifestJson.Fields(pair.Value, itemPath, new[] { "regex" }, new[] { "group" });
                string pattern = ManifestJson.String(pair.Value["regex"], itemPath + ".regex", MaxRegexPatternLength);
                int group = pair.Value["group"] == null ? 0 : ManifestJson.Integer(pair.Value["group"], itemPath + ".group");
                if (group < 0 || group > 32)
                {
                    throw new PluginManifestException(itemPath + ".group must be between 0 and 32");
                }

                try
                {
                    var compiled = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(RegexTimeoutMilliseconds));
                    if (group >= compiled.GetGroupNumbers().Length)
                    {
                        throw new PluginManifestException(itemPath + ".group exceeds regex capture group count");
                    }
                }
                catch (ArgumentException ex)
                {
                    throw new PluginManifestException(itemPath + ".regex is invalid: " + ex.Message, ex);
                }

                regexRules[key] = new WidgetRegexExtractDefinition
                {
                    Regex = pattern,
                    Group = group,
                };
            }

            return new WidgetFetchActionDefinition
            {
                Type = "fetchText",
                Url = url,
                Extract = new Dictionary<string, string>(StringComparer.Ordinal),
                ListExtract = new Dictionary<string, WidgetListExtractDefinition>(StringComparer.Ordinal),
                RegexExtract = regexRules,
            };
        }

        public static WidgetLayoutNodeDefinition ParseLayoutJson(JNode node, Dictionary<string, WidgetSlotDefinition> slots)
        {
            int nodeCount = 0;
            return ParseLayoutNode(node, "layout", 1, false, slots ?? new Dictionary<string, WidgetSlotDefinition>(StringComparer.Ordinal), ref nodeCount);
        }

        private static WidgetLayoutNodeDefinition ParseLayoutNode(
            JNode node,
            string path,
            int depth,
            bool insideList,
            Dictionary<string, WidgetSlotDefinition> slots,
            ref int nodeCount)
        {
            if (depth > MaxLayoutDepth)
            {
                throw new PluginManifestException(path + " exceeds layout depth limit of 6");
            }

            nodeCount++;
            if (nodeCount > MaxLayoutNodes)
            {
                throw new PluginManifestException(path + " exceeds layout node limit of 32");
            }

            ManifestJson.Object(node, path);
            string type = ManifestJson.String(node["type"], path + ".type", 16);
            switch (type)
            {
                case "box":
                {
                    ManifestJson.Fields(node, path, new[] { "type" }, new[] { "backgroundImage", "overlay", "padding", "effect", "child" });
                    string background = node["backgroundImage"] == null
                        ? null
                        : ValidateSlotRef(ManifestJson.String(node["backgroundImage"], path + ".backgroundImage", 128), path + ".backgroundImage", slots, insideList, "image");
                    WidgetEffectGraphDefinition effect = node["effect"] == null
                        ? null
                        : WidgetEffectParser.Parse(node["effect"], path + ".effect");
                    if (node["child"] == null && background == null && effect == null)
                    {
                        throw new PluginManifestException(path + ".child is required without backgroundImage or effect");
                    }

                    string overlay = node["overlay"] == null
                        ? "none"
                        : ValidateEnum(ManifestJson.String(node["overlay"], path + ".overlay", 16), path + ".overlay", "none", "scrim");
                    string padding = node["padding"] == null
                        ? "none"
                        : ValidateEnum(ManifestJson.String(node["padding"], path + ".padding", 16), path + ".padding", "none", "sm", "md");

                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        BackgroundImage = background,
                        Overlay = overlay,
                        Padding = padding,
                        Effect = effect,
                        Child = node["child"] == null ? null : ParseLayoutNode(node["child"], path + ".child", depth + 1, insideList, slots, ref nodeCount),
                        Children = new List<WidgetLayoutNodeDefinition>(),
                    };
                }
                case "stack":
                {
                    ManifestJson.Fields(node, path, new[] { "type", "children" }, new[] { "direction", "spacing" });
                    string direction = node["direction"] == null
                        ? "vertical"
                        : ValidateEnum(ManifestJson.String(node["direction"], path + ".direction", 16), path + ".direction", "vertical", "horizontal");
                    string spacing = node["spacing"] == null
                        ? "sm"
                        : ValidateEnum(ManifestJson.String(node["spacing"], path + ".spacing", 16), path + ".spacing", "xs", "sm", "md", "lg");
                    JNode array = ManifestJson.Array(node["children"], path + ".children");
                    if (array.Count == 0 || array.Count > MaxLayoutNodes)
                    {
                        throw new PluginManifestException(path + ".children has an invalid size");
                    }

                    var children = new List<WidgetLayoutNodeDefinition>();
                    for (int i = 0; i < array.Count; i++)
                    {
                        children.Add(ParseLayoutNode(array.Get(i), path + ".children[" + i + "]", depth + 1, insideList, slots, ref nodeCount));
                    }

                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Direction = direction,
                        Spacing = spacing,
                        Children = children,
                    };
                }
                case "text":
                {
                    ManifestJson.Fields(node, path, new[] { "type", "content" }, new[] { "role", "maxLines", "visibleWhen" });
                    string content = Text(node["content"], path + ".content", 8192, true);
                    string role = node["role"] == null
                        ? "body"
                        : ValidateEnum(ManifestJson.String(node["role"], path + ".role", 16), path + ".role", "title", "subtitle", "body", "caption");
                    int maxLines = node["maxLines"] == null ? 4 : ManifestJson.Integer(node["maxLines"], path + ".maxLines");
                    if (maxLines < 1 || maxLines > 10)
                    {
                        throw new PluginManifestException(path + ".maxLines must be between 1 and 10");
                    }

                    string visibleWhen = ParseVisibleWhen(node["visibleWhen"], path + ".visibleWhen", slots, insideList);
                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Content = content,
                        Role = role,
                        MaxLines = maxLines,
                        VisibleWhen = visibleWhen,
                        Children = new List<WidgetLayoutNodeDefinition>(),
                    };
                }
                case "image":
                {
                    ManifestJson.Fields(node, path, new[] { "type", "source" }, new[] { "height", "alt", "visibleWhen" });
                    string source = ValidateSlotRef(ManifestJson.String(node["source"], path + ".source", 128), path + ".source", slots, insideList, "image");
                    string height = node["height"] == null
                        ? "md"
                        : ValidateEnum(ManifestJson.String(node["height"], path + ".height", 16), path + ".height", "sm", "md", "lg");
                    string alt = node["alt"] == null ? string.Empty : Text(node["alt"], path + ".alt", 512, true);
                    string visibleWhen = ParseVisibleWhen(node["visibleWhen"], path + ".visibleWhen", slots, insideList);
                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Source = source,
                        Height = height,
                        Alt = alt,
                        VisibleWhen = visibleWhen,
                        Children = new List<WidgetLayoutNodeDefinition>(),
                    };
                }
                case "button":
                {
                    ManifestJson.Fields(node, path, new[] { "type", "label", "action" }, new[] { "style", "visibleWhen" });
                    string label = Text(node["label"], path + ".label", 1024, false);
                    string style = node["style"] == null
                        ? "ghost"
                        : ValidateEnum(ManifestJson.String(node["style"], path + ".style", 16), path + ".style", "primary", "ghost");
                    WidgetActionDefinition action = ParseButtonAction(node["action"], path + ".action", slots, insideList);
                    string visibleWhen = ParseVisibleWhen(node["visibleWhen"], path + ".visibleWhen", slots, insideList);
                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Label = label,
                        Style = style,
                        Action = action,
                        VisibleWhen = visibleWhen,
                        Children = new List<WidgetLayoutNodeDefinition>(),
                    };
                }
                case "badge":
                {
                    ManifestJson.Fields(node, path, new[] { "type", "content" }, new[] { "tone", "visibleWhen" });
                    string content = Text(node["content"], path + ".content", 256, false);
                    string tone = node["tone"] == null
                        ? "neutral"
                        : ValidateEnum(ManifestJson.String(node["tone"], path + ".tone", 16), path + ".tone", "accent", "neutral");
                    string visibleWhen = ParseVisibleWhen(node["visibleWhen"], path + ".visibleWhen", slots, insideList);
                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Content = content,
                        Tone = tone,
                        VisibleWhen = visibleWhen,
                        Children = new List<WidgetLayoutNodeDefinition>(),
                    };
                }
                case "list":
                {
                    if (insideList)
                    {
                        throw new PluginManifestException(path + " cannot nest a list inside another list");
                    }

                    ManifestJson.Fields(node, path, new[] { "type", "source", "itemTemplate" }, new[] { "maxItems" });
                    string source = ValidateSlotRef(ManifestJson.String(node["source"], path + ".source", 128), path + ".source", slots, false, "list");
                    string slotName = source.Substring(1);
                    int maxItems = node["maxItems"] == null
                        ? slots[slotName].MaxItems
                        : ManifestJson.Integer(node["maxItems"], path + ".maxItems");
                    if (maxItems < 1 || maxItems > MaxListItems)
                    {
                        throw new PluginManifestException(path + ".maxItems must be between 1 and 10");
                    }

                    WidgetLayoutNodeDefinition template = ParseLayoutNode(node["itemTemplate"], path + ".itemTemplate", depth + 1, true, slots, ref nodeCount);
                    return new WidgetLayoutNodeDefinition
                    {
                        Type = type,
                        Source = source,
                        MaxItems = maxItems,
                        ItemTemplate = template,
                        Children = new List<WidgetLayoutNodeDefinition>(),
                    };
                }
                default:
                    throw new PluginManifestException(path + ".type is an unsupported layout node");
            }
        }

        private static WidgetActionDefinition ParseButtonAction(
            JNode node,
            string path,
            Dictionary<string, WidgetSlotDefinition> slots,
            bool insideList)
        {
            ManifestJson.Object(node, path);
            string type = ManifestJson.String(node["type"], path + ".type", 32);
            if (type == "openUrl")
            {
                ManifestJson.Fields(node, path, new[] { "type", "url" }, new string[0]);
                string url = ManifestJson.String(node["url"], path + ".url", 2048);
                if (url.StartsWith("%", StringComparison.Ordinal))
                {
                    ValidateSlotRef(url, path + ".url", slots, insideList, "url");
                }
                else
                {
                    ManifestValidation.HttpsUrl(url, path + ".url");
                }

                return new WidgetActionDefinition { Type = type, Url = url };
            }

            if (type == "runCommand")
            {
                ManifestJson.Fields(node, path, new[] { "type", "id" }, new string[0]);
                string id = ManifestValidation.KeyName(ManifestJson.String(node["id"], path + ".id", 128), path + ".id");
                return new WidgetActionDefinition { Type = type, Id = id };
            }

            if (type == "emitEvent")
            {
                ManifestJson.Fields(node, path, new[] { "type", "id" }, new[] { "payload" });
                string id = ManifestValidation.KeyName(ManifestJson.String(node["id"], path + ".id", 128), path + ".id");
                string payloadJson = node["payload"] == null ? "{}" : node["payload"].Serialize();
                return new WidgetActionDefinition { Type = type, EventId = id, PayloadJson = payloadJson };
            }

            throw new PluginManifestException(path + ".type must be openUrl, runCommand, or emitEvent");
        }

        private static string ParseVisibleWhen(
            JNode node,
            string path,
            Dictionary<string, WidgetSlotDefinition> slots,
            bool insideList)
        {
            if (node == null)
            {
                return null;
            }

            string value = ManifestJson.String(node, path, 128);
            return ValidateSlotRef(value, path, slots, insideList, null);
        }

        private static string ValidateSlotRef(
            string value,
            string path,
            Dictionary<string, WidgetSlotDefinition> slots,
            bool insideList,
            string expectedType)
        {
            if (string.IsNullOrEmpty(value) || value[0] != '%' || value.Length == 1)
            {
                throw new PluginManifestException(path + " must be a %slot reference");
            }

            string name = ManifestValidation.KeyName(value.Substring(1), path);
            if (insideList && name.StartsWith("item.", StringComparison.Ordinal) && name.Length > 5)
            {
                return value;
            }

            WidgetSlotDefinition slot;
            if (!slots.TryGetValue(name, out slot))
            {
                throw new PluginManifestException(path + " references an undeclared slot: " + name);
            }

            if (expectedType != null && slot.Type != expectedType)
            {
                throw new PluginManifestException(path + " must reference a slot of type " + expectedType);
            }

            return value;
        }

        private static List<string> ParseSupportedSizes(JNode node, string path)
        {
            if (node == null)
            {
                return null;
            }

            JNode array = ManifestJson.Array(node, path);
            if (array.Count == 0 || array.Count > 3)
            {
                throw new PluginManifestException(path + " must contain between 1 and 3 sizes");
            }

            var result = new List<string>(array.Count);
            for (int i = 0; i < array.Count; i++)
            {
                string value = ValidateEnum(
                    ManifestJson.String(array.Get(i), path + "[" + i + "]", 8),
                    path + "[" + i + "]",
                    "sm",
                    "md",
                    "lg");
                if (result.Contains(value))
                {
                    throw new PluginManifestException(path + " contains duplicate size: " + value);
                }

                result.Add(value);
            }

            return result;
        }

        private static string ValidateEnum(string value, string path, params string[] allowed)
        {
            for (int i = 0; i < allowed.Length; i++)
            {
                if (string.Equals(value, allowed[i], StringComparison.Ordinal))
                {
                    return value;
                }
            }

            throw new PluginManifestException(path + " has an invalid value: " + value);
        }

        private static string Text(JNode node, string path, int maximumLength, bool allowEmpty)
        {
            if (allowEmpty && node != null && node.Type == JNodeType.String && node.AsString().Length == 0)
            {
                return string.Empty;
            }

            return ManifestJson.String(node, path, maximumLength);
        }

        private static string PrimitiveIdentity(L0Primitive primitive)
        {
            L0LocalePrimitive locale = primitive as L0LocalePrimitive;
            if (locale != null)
            {
                return "locale:" + locale.Culture;
            }

            return "widget:" + ((L0WidgetPrimitive)primitive).Id;
        }
    }
}
