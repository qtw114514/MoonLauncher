using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Nbt
{
    public sealed class NbtValue
    {
        private readonly List<KeyValuePair<string, NbtValue>> _members;
        private readonly Dictionary<string, int> _memberIndex;
        private readonly List<NbtValue> _items;

        private NbtValue(NbtTagType type)
        {
            Type = type;
            if (type == NbtTagType.Compound)
            {
                _members = new List<KeyValuePair<string, NbtValue>>();
                _memberIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            }
            else if (type == NbtTagType.List)
            {
                _items = new List<NbtValue>();
            }
        }

        public NbtTagType Type { get; private set; }

        public NbtTagType ElementType { get; private set; }

        public sbyte ByteValue { get; private set; }

        public short ShortValue { get; private set; }

        public int IntValue { get; private set; }

        public long LongValue { get; private set; }

        public float FloatValue { get; private set; }

        public double DoubleValue { get; private set; }

        public byte[] ByteArrayValue { get; private set; }

        public string StringValue { get; private set; }

        public IList<NbtValue> Items { get { return _items; } }

        public IReadOnlyList<KeyValuePair<string, NbtValue>> Members { get { return _members; } }

        public int Count
        {
            get
            {
                if (Type == NbtTagType.Compound) return _members.Count;
                if (Type == NbtTagType.List) return _items.Count;
                if (Type == NbtTagType.ByteArray) return ByteArrayValue.Length;
                if (Type == NbtTagType.IntArray) return IntArrayValue.Length;
                if (Type == NbtTagType.LongArray) return LongArrayValue.Length;
                return 0;
            }
        }

        public int[] IntArrayValue { get; private set; }

        public long[] LongArrayValue { get; private set; }

        public static NbtValue CreateByte(sbyte value) { return new NbtValue(NbtTagType.Byte) { ByteValue = value }; }
        public static NbtValue CreateShort(short value) { return new NbtValue(NbtTagType.Short) { ShortValue = value }; }
        public static NbtValue CreateInt(int value) { return new NbtValue(NbtTagType.Int) { IntValue = value }; }
        public static NbtValue CreateLong(long value) { return new NbtValue(NbtTagType.Long) { LongValue = value }; }
        public static NbtValue CreateFloat(float value) { return new NbtValue(NbtTagType.Float) { FloatValue = value }; }
        public static NbtValue CreateDouble(double value) { return new NbtValue(NbtTagType.Double) { DoubleValue = value }; }
        public static NbtValue CreateByteArray(byte[] value) { return new NbtValue(NbtTagType.ByteArray) { ByteArrayValue = (byte[])value.Clone() }; }
        public static NbtValue CreateIntArray(int[] value) { return new NbtValue(NbtTagType.IntArray) { IntArrayValue = (int[])value.Clone() }; }
        public static NbtValue CreateLongArray(long[] value) { return new NbtValue(NbtTagType.LongArray) { LongArrayValue = (long[])value.Clone() }; }
        public static NbtValue CreateString(string value) { return new NbtValue(NbtTagType.String) { StringValue = value ?? string.Empty }; }

        public static NbtValue CreateList(NbtTagType elementType)
        {
            if (elementType != NbtTagType.End && !IsValueType(elementType))
            {
                throw new ArgumentOutOfRangeException("elementType");
            }

            return new NbtValue(NbtTagType.List) { ElementType = elementType };
        }

        public static NbtValue CreateCompound()
        {
            return new NbtValue(NbtTagType.Compound);
        }

        public NbtValue this[string name]
        {
            get
            {
                RequireCompound();
                int index = IndexOf(name);
                return index >= 0 ? _members[index].Value : null;
            }
            set
            {
                RequireCompound();
                if (value == null) throw new ArgumentNullException("value");
                int index = IndexOf(name);
                if (index >= 0)
                {
                    _members[index] = new KeyValuePair<string, NbtValue>(name, value);
                }
                else
                {
                    _memberIndex.Add(name, _members.Count);
                    _members.Add(new KeyValuePair<string, NbtValue>(name, value));
                }
            }
        }

        public void Add(string name, NbtValue value)
        {
            RequireCompound();
            if (name == null) throw new ArgumentNullException("name");
            if (value == null) throw new ArgumentNullException("value");
            if (_memberIndex.ContainsKey(name)) throw new ArgumentException("Duplicate NBT key: " + name, "name");
            _memberIndex.Add(name, _members.Count);
            _members.Add(new KeyValuePair<string, NbtValue>(name, value));
        }

        public bool Remove(string name)
        {
            RequireCompound();
            int index = IndexOf(name);
            if (index < 0) return false;
            _members.RemoveAt(index);
            _memberIndex.Remove(name);
            for (int i = index; i < _members.Count; i++)
            {
                _memberIndex[_members[i].Key] = i;
            }

            return true;
        }

        public void Add(NbtValue item)
        {
            if (Type != NbtTagType.List) throw new InvalidOperationException("Not an NBT list.");
            if (item == null) throw new ArgumentNullException("item");
            if (ElementType == NbtTagType.End && _items.Count == 0)
            {
                ElementType = item.Type;
            }
            else if (item.Type != ElementType)
            {
                throw new ArgumentException("List element type mismatch.", "item");
            }

            _items.Add(item);
        }

        public static bool IsValueType(NbtTagType type)
        {
            return type >= NbtTagType.Byte && type <= NbtTagType.LongArray;
        }

        private int IndexOf(string name)
        {
            if (name == null) throw new ArgumentNullException("name");
            int index;
            return _memberIndex.TryGetValue(name, out index) ? index : -1;
        }

        private void RequireCompound()
        {
            if (Type != NbtTagType.Compound) throw new InvalidOperationException("Not an NBT compound.");
        }
    }
}
