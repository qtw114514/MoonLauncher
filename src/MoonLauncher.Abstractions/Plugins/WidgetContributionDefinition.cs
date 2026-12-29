using System.Collections.Generic;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class WidgetContributionDefinition
    {
        public string Slot { get; set; }
        public string Size { get; set; }
        public IList<string> SupportedSizes { get; set; }
        public int CacheSeconds { get; set; }
        public IDictionary<string, WidgetSlotDefinition> Slots { get; set; }
        public IList<WidgetFetchActionDefinition> StartupActions { get; set; }
        public WidgetLayoutNodeDefinition Layout { get; set; }
    }

    public sealed class WidgetSlotDefinition
    {
        public string Type { get; set; }
        public string DefaultValue { get; set; }
        public int MaxItems { get; set; }
    }

    public sealed class WidgetListExtractDefinition
    {
        public string Path { get; set; }
        public int MaxItems { get; set; }
        public IDictionary<string, string> Fields { get; set; }
    }

    public sealed class WidgetRegexExtractDefinition
    {
        public string Regex { get; set; }
        public int Group { get; set; }
    }

    public sealed class WidgetFetchActionDefinition
    {
        public string Type { get; set; }
        public string Url { get; set; }
        public IDictionary<string, string> Extract { get; set; }
        public IDictionary<string, WidgetListExtractDefinition> ListExtract { get; set; }
        public IDictionary<string, WidgetRegexExtractDefinition> RegexExtract { get; set; }
    }

    public sealed class WidgetActionDefinition
    {
        public string Type { get; set; }
        public string Url { get; set; }
        public string Id { get; set; }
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
        public string Source { get; set; }
        public string Height { get; set; }
        public string Alt { get; set; }
        public string Label { get; set; }
        public string Style { get; set; }
        public string Tone { get; set; }
        public int MaxItems { get; set; }
        public string VisibleWhen { get; set; }
        public WidgetActionDefinition Action { get; set; }
        public WidgetLayoutNodeDefinition Child { get; set; }
        public IList<WidgetLayoutNodeDefinition> Children { get; set; }
        public WidgetLayoutNodeDefinition ItemTemplate { get; set; }
    }
}
