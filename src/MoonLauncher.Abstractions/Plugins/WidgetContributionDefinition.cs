using System.Collections.Generic;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class WidgetContributionDefinition
    {
        public string Slot { get; set; }
        public int CacheSeconds { get; set; }
        public IDictionary<string, string> Defaults { get; set; }
        public IList<WidgetFetchActionDefinition> StartupActions { get; set; }
        public WidgetLayoutNodeDefinition Layout { get; set; }
        public IDictionary<string, string> Tokens { get; set; }
        public string PageKey { get; set; }
        public string Position { get; set; } = "auto";
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public sealed class WidgetFetchActionDefinition
    {
        public string Type { get; set; }
        public string Url { get; set; }
        public IDictionary<string, string> Extract { get; set; }
    }

    public sealed class WidgetActionDefinition
    {
        public string Type { get; set; }
        public string Url { get; set; }
        public string Method { get; set; }
        public string Args { get; set; }
        public IDictionary<string, string> Extract { get; set; }
    }

    public sealed class WidgetLayoutNodeDefinition
    {
        public string Type { get; set; }
        public string BackgroundImage { get; set; }
        public string Overlay { get; set; }
        public string Padding { get; set; }
        public string Direction { get; set; }
        public string Spacing { get; set; }
        public string Content { get; set; }
        public string Role { get; set; }
        public int MaxLines { get; set; }
        public string Label { get; set; }
        public string Style { get; set; }
        public WidgetActionDefinition Action { get; set; }
        public WidgetLayoutNodeDefinition Child { get; set; }
        public IList<WidgetLayoutNodeDefinition> Children { get; set; }
    }
}
