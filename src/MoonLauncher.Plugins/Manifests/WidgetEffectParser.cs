using System;
using System.Collections.Generic;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.Manifests
{
    public static class WidgetEffectParser
    {
        public const int MaxEffectNodes = 8;

        public static WidgetEffectGraphDefinition Parse(JNode node, string path)
        {
            ManifestJson.Object(node, path);
            ManifestJson.Fields(node, path, new[] { "nodes" }, new string[0]);
            JNode array = ManifestJson.Array(node["nodes"], path + ".nodes");
            if (array.Count == 0 || array.Count > MaxEffectNodes)
            {
                throw new PluginManifestException(path + ".nodes must contain between 1 and 8 items");
            }

            var nodes = new List<WidgetEffectNodeDefinition>(array.Count);
            for (int i = 0; i < array.Count; i++)
            {
                nodes.Add(ParseNode(array.Get(i), path + ".nodes[" + i + "]"));
            }

            return new WidgetEffectGraphDefinition { Nodes = nodes };
        }

        private static WidgetEffectNodeDefinition ParseNode(JNode node, string path)
        {
            ManifestJson.Object(node, path);
            string type = ManifestJson.String(node["type"], path + ".type", 32);
            switch (type)
            {
                case "backdrop":
                    ManifestJson.Fields(node, path, new[] { "type" }, new string[0]);
                    return new WidgetEffectNodeDefinition { Type = type };

                case "blur":
                    ManifestJson.Fields(node, path, new[] { "type", "radius" }, new string[0]);
                    return new WidgetEffectNodeDefinition
                    {
                        Type = type,
                        Radius = NumberInRange(node["radius"], path + ".radius", 0, 40),
                    };

                case "displace":
                    ManifestJson.Fields(node, path, new[] { "type", "normalMap", "strength" }, new string[0]);
                    return new WidgetEffectNodeDefinition
                    {
                        Type = type,
                        NormalMap = ManifestValidation.KeyName(ManifestJson.String(node["normalMap"], path + ".normalMap", 128), path + ".normalMap"),
                        Strength = NumberInRange(node["strength"], path + ".strength", 0, 48),
                    };

                case "chromaticAberration":
                    ManifestJson.Fields(node, path, new[] { "type", "offset" }, new string[0]);
                    return new WidgetEffectNodeDefinition
                    {
                        Type = type,
                        Offset = NumberInRange(node["offset"], path + ".offset", 0, 8),
                    };

                case "specularRim":
                    ManifestJson.Fields(
                        node,
                        path,
                        new[] { "type" },
                        new[] { "lightX", "lightY", "intensity", "sharpness" });
                    return new WidgetEffectNodeDefinition
                    {
                        Type = type,
                        LightX = node["lightX"] == null ? 0.25 : NumberInRange(node["lightX"], path + ".lightX", 0, 1),
                        LightY = node["lightY"] == null ? 0.15 : NumberInRange(node["lightY"], path + ".lightY", 0, 1),
                        Intensity = node["intensity"] == null ? 0.75 : NumberInRange(node["intensity"], path + ".intensity", 0, 2),
                        Sharpness = node["sharpness"] == null ? 3.0 : NumberInRange(node["sharpness"], path + ".sharpness", 0.5, 16),
                    };

                case "tint":
                    ManifestJson.Fields(node, path, new[] { "type", "color", "opacity" }, new string[0]);
                    string color = ManifestJson.String(node["color"], path + ".color", 9);
                    if (!IsHexColor(color))
                    {
                        throw new PluginManifestException(path + ".color must be #RRGGBB or #AARRGGBB");
                    }

                    return new WidgetEffectNodeDefinition
                    {
                        Type = type,
                        Color = color.ToUpperInvariant(),
                        Opacity = NumberInRange(node["opacity"], path + ".opacity", 0, 1),
                    };

                case "noise":
                    ManifestJson.Fields(node, path, new[] { "type", "strength" }, new string[0]);
                    return new WidgetEffectNodeDefinition
                    {
                        Type = type,
                        Strength = NumberInRange(node["strength"], path + ".strength", 0, 0.2),
                    };

                default:
                    throw new PluginManifestException(path + ".type is an unsupported effect node: " + type);
            }
        }

        private static double NumberInRange(JNode node, string path, double min, double max)
        {
            if (node == null || node.Type != JNodeType.Number)
            {
                throw new PluginManifestException(path + " must be a number");
            }

            double value = node.AsNumber();
            if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max)
            {
                throw new PluginManifestException(path + " must be between " + min + " and " + max);
            }

            return value;
        }

        private static bool IsHexColor(string value)
        {
            if (string.IsNullOrEmpty(value) || (value.Length != 7 && value.Length != 9) || value[0] != '#')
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
    }
}
