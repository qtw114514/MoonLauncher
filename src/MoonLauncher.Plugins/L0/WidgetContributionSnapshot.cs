using System;
using System.Collections.Generic;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.Plugins.L0
{
    internal static class WidgetContributionSnapshot
    {
        public static WidgetContributionDefinition Copy(WidgetContributionDefinition source, Func<string, string> localize)
        {
            if (source == null)
            {
                return null;
            }

            Func<string, string> transform = localize ?? (value => value);
            var slots = new Dictionary<string, WidgetSlotDefinition>(StringComparer.Ordinal);
            if (source.Slots != null)
            {
                foreach (KeyValuePair<string, WidgetSlotDefinition> pair in source.Slots)
                {
                    if (pair.Value == null)
                    {
                        continue;
                    }

                    slots[pair.Key] = new WidgetSlotDefinition
                    {
                        Type = pair.Value.Type,
                        DefaultValue = pair.Value.Type == "text" ? transform(pair.Value.DefaultValue) : pair.Value.DefaultValue,
                        MaxItems = pair.Value.MaxItems,
                    };
                }
            }

            var actions = new List<WidgetFetchActionDefinition>();
            if (source.StartupActions != null)
            {
                foreach (WidgetFetchActionDefinition action in source.StartupActions)
                {
                    if (action == null)
                    {
                        continue;
                    }

                    var extract = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (action.Extract != null)
                    {
                        foreach (KeyValuePair<string, string> pair in action.Extract)
                        {
                            extract[pair.Key] = pair.Value;
                        }
                    }

                    var listExtract = new Dictionary<string, WidgetListExtractDefinition>(StringComparer.Ordinal);
                    if (action.ListExtract != null)
                    {
                        foreach (KeyValuePair<string, WidgetListExtractDefinition> pair in action.ListExtract)
                        {
                            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
                            if (pair.Value != null && pair.Value.Fields != null)
                            {
                                foreach (KeyValuePair<string, string> field in pair.Value.Fields)
                                {
                                    fields[field.Key] = field.Value;
                                }
                            }

                            listExtract[pair.Key] = new WidgetListExtractDefinition
                            {
                                Path = pair.Value == null ? string.Empty : pair.Value.Path,
                                MaxItems = pair.Value == null ? 0 : pair.Value.MaxItems,
                                Fields = fields,
                            };
                        }
                    }

                    var regexExtract = new Dictionary<string, WidgetRegexExtractDefinition>(StringComparer.Ordinal);
                    if (action.RegexExtract != null)
                    {
                        foreach (KeyValuePair<string, WidgetRegexExtractDefinition> pair in action.RegexExtract)
                        {
                            regexExtract[pair.Key] = new WidgetRegexExtractDefinition
                            {
                                Regex = pair.Value == null ? string.Empty : pair.Value.Regex,
                                Group = pair.Value == null ? 0 : pair.Value.Group,
                            };
                        }
                    }

                    actions.Add(new WidgetFetchActionDefinition
                    {
                        Type = action.Type,
                        Url = action.Url,
                        Extract = extract,
                        ListExtract = listExtract,
                        RegexExtract = regexExtract,
                    });
                }
            }

            var supportedSizes = new List<string>();
            if (source.SupportedSizes != null)
            {
                for (int i = 0; i < source.SupportedSizes.Count; i++)
                {
                    string candidate = source.SupportedSizes[i];
                    if (!string.IsNullOrEmpty(candidate) && !supportedSizes.Contains(candidate))
                    {
                        supportedSizes.Add(candidate);
                    }
                }
            }

            if (supportedSizes.Count == 0 && !string.IsNullOrEmpty(source.Size))
            {
                supportedSizes.Add(source.Size);
            }

            return new WidgetContributionDefinition
            {
                Slot = source.Slot,
                Size = source.Size,
                SupportedSizes = supportedSizes,
                CacheSeconds = source.CacheSeconds,
                Slots = slots,
                StartupActions = actions,
                Layout = CopyNode(source.Layout, transform),
            };
        }

        private static WidgetLayoutNodeDefinition CopyNode(WidgetLayoutNodeDefinition source, Func<string, string> localize)
        {
            if (source == null)
            {
                return null;
            }

            WidgetActionDefinition action = source.Action == null
                ? null
                : new WidgetActionDefinition
                {
                    Type = source.Action.Type,
                    Url = source.Action.Url,
                    Id = source.Action.Id,
                    EventId = source.Action.EventId,
                    PayloadJson = source.Action.PayloadJson,
                };

            WidgetEffectGraphDefinition effect = CopyEffect(source.Effect);

            var children = new List<WidgetLayoutNodeDefinition>();
            if (source.Children != null)
            {
                for (int i = 0; i < source.Children.Count; i++)
                {
                    children.Add(CopyNode(source.Children[i], localize));
                }
            }

            return new WidgetLayoutNodeDefinition
            {
                Type = source.Type,
                BackgroundImage = source.BackgroundImage,
                Overlay = source.Overlay,
                Padding = source.Padding,
                Direction = source.Direction,
                Spacing = source.Spacing,
                Content = localize(source.Content),
                Role = source.Role,
                MaxLines = source.MaxLines,
                Source = source.Source,
                Height = source.Height,
                Alt = localize(source.Alt),
                Label = localize(source.Label),
                Style = source.Style,
                Tone = source.Tone,
                MaxItems = source.MaxItems,
                VisibleWhen = source.VisibleWhen,
                Effect = effect,
                Action = action,
                Child = CopyNode(source.Child, localize),
                Children = children,
                ItemTemplate = CopyNode(source.ItemTemplate, localize),
            };
        }

        private static WidgetEffectGraphDefinition CopyEffect(WidgetEffectGraphDefinition source)
        {
            if (source == null || source.Nodes == null || source.Nodes.Count == 0)
            {
                return null;
            }

            var nodes = new List<WidgetEffectNodeDefinition>(source.Nodes.Count);
            for (int i = 0; i < source.Nodes.Count; i++)
            {
                WidgetEffectNodeDefinition node = source.Nodes[i];
                if (node == null)
                {
                    continue;
                }

                nodes.Add(new WidgetEffectNodeDefinition
                {
                    Type = node.Type,
                    Radius = node.Radius,
                    NormalMap = node.NormalMap,
                    Strength = node.Strength,
                    Offset = node.Offset,
                    LightX = node.LightX,
                    LightY = node.LightY,
                    Intensity = node.Intensity,
                    Sharpness = node.Sharpness,
                    Color = node.Color,
                    Opacity = node.Opacity,
                });
            }

            return new WidgetEffectGraphDefinition { Nodes = nodes };
        }
    }
}
