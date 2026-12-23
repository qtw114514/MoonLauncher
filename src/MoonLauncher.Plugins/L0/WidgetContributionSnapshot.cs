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
            var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
            if (source.Defaults != null)
            {
                foreach (var pair in source.Defaults)
                {
                    defaults[pair.Key] = transform(pair.Value);
                }
            }

            var actions = new List<WidgetFetchActionDefinition>();
            if (source.StartupActions != null)
            {
                foreach (WidgetFetchActionDefinition action in source.StartupActions)
                {
                    var extract = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (action.Extract != null)
                    {
                        foreach (var pair in action.Extract)
                        {
                            extract[pair.Key] = pair.Value;
                        }
                    }

                    actions.Add(new WidgetFetchActionDefinition { Type = action.Type, Url = action.Url, Extract = extract });
                }
            }

            var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
            if (source.Tokens != null)
            {
                foreach (var pair in source.Tokens)
                {
                    tokens[pair.Key] = pair.Value;
                }
            }

            return new WidgetContributionDefinition
            {
                Slot = source.Slot,
                Position = source.Position ?? "auto",
                Width = source.Width,
                Height = source.Height,
                CacheSeconds = source.CacheSeconds,
                Defaults = defaults,
                StartupActions = actions,
                Layout = CopyNode(source.Layout, transform),
                Tokens = tokens,
                PageKey = source.PageKey
            };
        }

        private static WidgetLayoutNodeDefinition CopyNode(WidgetLayoutNodeDefinition source, Func<string, string> localize)
        {
            if (source == null)
            {
                return null;
            }

            Dictionary<string, string> actionExtract = null;
            if (source.Action != null && source.Action.Extract != null)
            {
                actionExtract = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> pair in source.Action.Extract)
                {
                    actionExtract[pair.Key] = pair.Value;
                }
            }

            WidgetActionDefinition action = source.Action == null
                ? null
                : new WidgetActionDefinition
                {
                    Type = source.Action.Type,
                    Url = source.Action.Url,
                    Method = source.Action.Method,
                    Args = source.Action.Args,
                    Extract = actionExtract
                };
            var children = new List<WidgetLayoutNodeDefinition>();
            if (source.Children != null)
            {
                foreach (WidgetLayoutNodeDefinition child in source.Children)
                {
                    children.Add(CopyNode(child, localize));
                }
            }

            return new WidgetLayoutNodeDefinition
            {
                Type = source.Type,
                BackgroundImage = localize(source.BackgroundImage),
                Overlay = source.Overlay,
                Padding = source.Padding,
                Direction = source.Direction,
                Spacing = source.Spacing,
                Content = localize(source.Content),
                Role = source.Role,
                MaxLines = source.MaxLines,
                Label = localize(source.Label),
                Style = source.Style,
                Action = action,
                Child = CopyNode(source.Child, localize),
                Children = children
            };
        }
    }
}
