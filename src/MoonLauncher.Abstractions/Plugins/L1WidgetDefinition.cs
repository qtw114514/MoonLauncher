namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class L1WidgetDefinition
    {
        public L1WidgetDefinition(string id, string title, string description, string icon)
        {
            Id = id;
            Title = title;
            Description = description;
            Icon = icon;
        }

        public string Id { get; private set; }

        public string Title { get; private set; }

        public string Description { get; private set; }

        public string Icon { get; private set; }
    }
}
