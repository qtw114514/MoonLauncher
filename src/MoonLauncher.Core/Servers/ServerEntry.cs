using MoonLauncher.Core.Nbt;

namespace MoonLauncher.Core.Servers
{
    // 包装原始 NBT Compound，编辑 name/ip 时保留 icon、acceptTextures 及未知字段
    public sealed class ServerEntry
    {
        internal ServerEntry(NbtValue tag)
        {
            Tag = tag;
        }

        public NbtValue Tag { get; private set; }

        public string Name
        {
            get { return GetString("name"); }
            set { Tag["name"] = NbtValue.CreateString(value ?? string.Empty); }
        }

        public string Address
        {
            get { return GetString("ip"); }
            set { Tag["ip"] = NbtValue.CreateString(value ?? string.Empty); }
        }

        public static ServerEntry Create(string name, string address)
        {
            var tag = NbtValue.CreateCompound();
            var entry = new ServerEntry(tag);
            entry.Name = name;
            entry.Address = address;
            return entry;
        }

        private string GetString(string key)
        {
            NbtValue value = Tag[key];
            return value != null && value.Type == NbtTagType.String ? value.StringValue : string.Empty;
        }
    }
}
