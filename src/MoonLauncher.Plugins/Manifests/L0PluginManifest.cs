using System;
using System.Collections.Generic;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.Plugins.Manifests
{
    public sealed class L0PluginManifest
    {
        internal L0PluginManifest(
            int schema,
            string id,
            string version,
            string name,
            string author,
            string description,
            string minHostVersion,
            IList<string> hosts,
            IList<L0Primitive> primitives)
        {
            Schema = schema;
            Id = id;
            Version = version;
            Kind = "l0";
            Name = name ?? string.Empty;
            Author = author ?? string.Empty;
            Description = description ?? string.Empty;
            MinHostVersion = minHostVersion ?? string.Empty;
            Hosts = new List<string>(hosts ?? new string[0]).AsReadOnly();
            Primitives = new List<L0Primitive>(primitives ?? new L0Primitive[0]).AsReadOnly();
        }

        public int Schema { get; private set; }

        public string Kind { get; private set; }

        public string Id { get; private set; }

        public string Version { get; private set; }

        public string Name { get; private set; }

        public string Author { get; private set; }

        public string Description { get; private set; }

        public string MinHostVersion { get; private set; }

        public IList<string> Hosts { get; private set; }

        public IList<L0Primitive> Primitives { get; private set; }
    }

    public abstract class L0Primitive
    {
        internal L0Primitive(string type)
        {
            Type = type;
        }

        public string Type { get; private set; }
    }

    public sealed class L0WidgetPrimitive : L0Primitive
    {
        internal L0WidgetPrimitive(
            string id,
            string title,
            string description,
            string icon,
            WidgetContributionDefinition contribution = null)
            : base("widget")
        {
            Id = id;
            Title = title;
            Description = description;
            Icon = icon;
            Contribution = contribution;
        }

        public string Id { get; private set; }

        public string Title { get; private set; }

        public string Description { get; private set; }

        public string Icon { get; private set; }

        public WidgetContributionDefinition Contribution { get; internal set; }
    }

    public sealed class L0LocalePrimitive : L0Primitive
    {
        internal L0LocalePrimitive(string culture, IDictionary<string, string> entries)
            : base("locale")
        {
            Culture = culture;
            Entries = new Dictionary<string, string>(entries, StringComparer.Ordinal);
        }

        public string Culture { get; private set; }

        public IReadOnlyDictionary<string, string> Entries { get; private set; }
    }
}
