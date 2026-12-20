using System;
using System.Collections.Generic;

namespace MoonLauncher.Plugins.Manifests
{
    public sealed class L0PluginManifest
    {
        internal L0PluginManifest(string id, string version, IList<L0Primitive> primitives, IList<WidgetPermission> permissions = null, string kind = "l0")
        {
            Id = id;
            Version = version;
            Kind = kind;
            Primitives = new List<L0Primitive>(primitives).AsReadOnly();
            Permissions = new List<WidgetPermission>(permissions ?? new WidgetPermission[0]).AsReadOnly();
        }

        public string Kind { get; private set; }

        public string Id { get; private set; }

        public string Version { get; private set; }

        public IList<L0Primitive> Primitives { get; private set; }

        public IList<WidgetPermission> Permissions { get; private set; }
    }

    public sealed class WidgetPermission
    {
        internal WidgetPermission(string type, string domain)
        {
            Type = type;
            Domain = domain;
        }

        public string Type { get; private set; }

        public string Domain { get; private set; }
    }

    public abstract class L0Primitive
    {
        internal L0Primitive(string type)
        {
            Type = type;
        }

        public string Type { get; private set; }
    }

    public sealed class L0CommandPrimitive : L0Primitive
    {
        internal L0CommandPrimitive(string id, string title, string action)
            : base("command")
        {
            Id = id;
            Title = title;
            Action = action;
        }

        public string Id { get; private set; }

        public string Title { get; private set; }

        public string Action { get; private set; }
    }

    public sealed class L0SettingPrimitive : L0Primitive
    {
        internal L0SettingPrimitive(string key, string title, L0SettingValueType valueType, object defaultValue)
            : base("setting")
        {
            Key = key;
            Title = title;
            ValueType = valueType;
            DefaultValue = defaultValue;
        }

        public string Key { get; private set; }

        public string Title { get; private set; }

        public L0SettingValueType ValueType { get; private set; }

        public object DefaultValue { get; private set; }
    }

    public enum L0SettingValueType
    {
        String,
        Boolean,
        Number,
        Integer,
    }

    public sealed class L0MirrorPrimitive : L0Primitive
    {
        internal L0MirrorPrimitive(string id, Uri sourcePrefix, Uri targetPrefix)
            : base("mirror")
        {
            Id = id;
            SourcePrefix = sourcePrefix;
            TargetPrefix = targetPrefix;
        }

        public string Id { get; private set; }

        public Uri SourcePrefix { get; private set; }

        public Uri TargetPrefix { get; private set; }
    }

    public sealed class L0WidgetPrimitive : L0Primitive
    {
        internal L0WidgetPrimitive(string id, string title, string description, string icon)
            : base("widget")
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

        public MoonLauncher.Abstractions.Plugins.WidgetContributionDefinition Contribution { get; internal set; }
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
