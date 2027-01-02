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
        public string EventId { get; set; }
        public string PayloadJson { get; set; }
    }

    public sealed class WidgetEffectGraphDefinition
    {
        public IList<WidgetEffectNodeDefinition> Nodes { get; set; }
    }

    public sealed class WidgetEffectNodeDefinition
    {
        public string Type { get; set; }
        public double Radius { get; set; }
        public string NormalMap { get; set; }
        public double Strength { get; set; }
        public double Offset { get; set; }
        public double LightX { get; set; }
        public double LightY { get; set; }
        public double Intensity { get; set; }
        public double Sharpness { get; set; }
        public string Color { get; set; }
        public double Opacity { get; set; }
    }

    public sealed class WidgetNormalMapAsset
    {
        public string Id { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public byte[] RgbaBytes { get; set; }
    }

    public sealed class WidgetThemeOverrideDefinition
    {
        public string Accent { get; set; }
        public double? CornerRadiusWidget { get; set; }
        public string Material { get; set; }
        public IDictionary<string, string> Colors { get; set; }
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
        public WidgetEffectGraphDefinition Effect { get; set; }
        public WidgetActionDefinition Action { get; set; }
        public WidgetLayoutNodeDefinition Child { get; set; }
        public IList<WidgetLayoutNodeDefinition> Children { get; set; }
        public WidgetLayoutNodeDefinition ItemTemplate { get; set; }
    }
}
