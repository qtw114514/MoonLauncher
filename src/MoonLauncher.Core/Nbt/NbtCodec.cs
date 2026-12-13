using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MoonLauncher.Core.Nbt
{
    // 受限二进制 NBT 编解码：大端序、限制嵌套深度/集合大小/解压体积，拒绝畸形输入
    public static class NbtCodec
    {
        public const int MaxDepth = 32;
        public const int MaxCollectionSize = 65536;
        public const int MaxStringBytes = 65535;
        public const int MaxUncompressedBytes = 16 * 1024 * 1024;

        public static NbtValue Read(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            var reader = new Reader(stream);
            return reader.ReadRoot();
        }

        public static NbtValue Read(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length > MaxUncompressedBytes) throw new NbtFormatException("NBT payload exceeds size limit.");
            using (var stream = new MemoryStream(bytes, false))
            {
                NbtValue root = Read(stream);
                if (stream.Position != stream.Length)
                {
                    throw new NbtFormatException("Trailing data after NBT root tag.");
                }

                return root;
            }
        }

        public static NbtValue ReadGzip(Stream compressed)
        {
            if (compressed == null) throw new ArgumentNullException("compressed");
            using (var gzip = new GZipStream(compressed, CompressionMode.Decompress))
            using (var buffer = new MemoryStream())
            {
                CopyLimited(gzip, buffer, MaxUncompressedBytes);
                return Read(buffer.ToArray());
            }
        }

        public static NbtValue ReadGzip(byte[] compressed)
        {
            if (compressed == null) throw new ArgumentNullException("compressed");
            using (var stream = new MemoryStream(compressed, false))
            {
                return ReadGzip(stream);
            }
        }

        public static byte[] Write(NbtValue root)
        {
            var writer = new Writer();
            writer.WriteRoot(root);
            return writer.ToArray();
        }

        public static byte[] WriteGzip(NbtValue root)
        {
            byte[] raw = Write(root);
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
                {
                    gzip.Write(raw, 0, raw.Length);
                }

                return output.ToArray();
            }
        }

        private static void CopyLimited(Stream source, Stream destination, int limit)
        {
            var buffer = new byte[8192];
            int total = 0;
            while (true)
            {
                int read = source.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;
                total += read;
                if (total > limit) throw new NbtFormatException("NBT payload exceeds size limit.");
                destination.Write(buffer, 0, read);
            }
        }

        private sealed class Reader
        {
            private readonly Stream _stream;

            public Reader(Stream stream)
            {
                _stream = stream;
            }

            public NbtValue ReadRoot()
            {
                byte type = ReadByte();
                if (type != (byte)NbtTagType.Compound)
                {
                    throw new NbtFormatException("NBT root tag must be a Compound.");
                }

                ReadString(); // root name（通常为 ""）
                return ReadCompound(1);
            }

            private NbtValue ReadPayload(NbtTagType type, int depth)
            {
                if (depth > MaxDepth) throw new NbtFormatException("NBT nesting depth exceeds limit.");
                switch (type)
                {
                    case NbtTagType.Byte:
                        return NbtValue.CreateByte(unchecked((sbyte)ReadByte()));
                    case NbtTagType.Short:
                        return NbtValue.CreateShort(ReadInt16());
                    case NbtTagType.Int:
                        return NbtValue.CreateInt(ReadInt32());
                    case NbtTagType.Long:
                        return NbtValue.CreateLong(ReadInt64());
                    case NbtTagType.Float:
                        return NbtValue.CreateFloat(BitConverter.ToSingle(BitConverter.GetBytes(ReadUInt32()), 0));
                    case NbtTagType.Double:
                        return NbtValue.CreateDouble(BitConverter.Int64BitsToDouble(ReadInt64()));
                    case NbtTagType.ByteArray:
                        return NbtValue.CreateByteArray(ReadBytes(ReadLength()));
                    case NbtTagType.String:
                        return NbtValue.CreateString(ReadString());
                    case NbtTagType.List:
                        return ReadList(depth);
                    case NbtTagType.Compound:
                        return ReadCompound(depth);
                    case NbtTagType.IntArray:
                        return ReadIntArray();
                    case NbtTagType.LongArray:
                        return ReadLongArray();
                    default:
                        throw new NbtFormatException("Unsupported NBT tag type: " + (byte)type);
                }
            }

            private NbtValue ReadCompound(int depth)
            {
                var compound = NbtValue.CreateCompound();
                int count = 0;
                while (true)
                {
                    NbtTagType type = (NbtTagType)ReadByte();
                    if (type == NbtTagType.End) break;
                    if (!NbtValue.IsValueType(type))
                    {
                        throw new NbtFormatException("Invalid NBT compound tag type: " + (byte)type);
                    }

                    if (++count > MaxCollectionSize)
                    {
                        throw new NbtFormatException("NBT compound exceeds entry limit.");
                    }

                    string name = ReadString();
                    if (compound[name] != null)
                    {
                        throw new NbtFormatException("Duplicate NBT compound key: " + name);
                    }

                    compound.Add(name, ReadPayload(type, depth + 1));
                }

                return compound;
            }

            private NbtValue ReadList(int depth)
            {
                NbtTagType elementType = (NbtTagType)ReadByte();
                int count = ReadLength();
                if (count == 0 && elementType == NbtTagType.End)
                {
                    return NbtValue.CreateList(NbtTagType.End);
                }

                if (!NbtValue.IsValueType(elementType))
                {
                    throw new NbtFormatException("Invalid NBT list element type: " + (byte)elementType);
                }

                var list = NbtValue.CreateList(elementType);
                for (int i = 0; i < count; i++)
                {
                    list.Add(ReadPayload(elementType, depth + 1));
                }

                return list;
            }

            private NbtValue ReadIntArray()
            {
                int count = ReadLength();
                var values = new int[count];
                for (int i = 0; i < count; i++) values[i] = ReadInt32();
                return NbtValue.CreateIntArray(values);
            }

            private NbtValue ReadLongArray()
            {
                int count = ReadLength();
                var values = new long[count];
                for (int i = 0; i < count; i++) values[i] = ReadInt64();
                return NbtValue.CreateLongArray(values);
            }

            private string ReadString()
            {
                int length = ReadUInt16();
                if (length == 0) return string.Empty;
                byte[] bytes = ReadBytes(length);
                return DecodeJavaUtf8(bytes);
            }

            private int ReadLength()
            {
                int value = ReadInt32();
                if (value < 0 || value > MaxCollectionSize)
                {
                    throw new NbtFormatException("NBT collection length out of range: " + value);
                }

                return value;
            }

            private byte ReadByte()
            {
                int value = _stream.ReadByte();
                if (value < 0) throw new NbtFormatException("Unexpected end of NBT stream.");
                return (byte)value;
            }

            private ushort ReadUInt16()
            {
                byte[] bytes = ReadBytes(2);
                return (ushort)((bytes[0] << 8) | bytes[1]);
            }

            private short ReadInt16()
            {
                return unchecked((short)ReadUInt16());
            }

            private uint ReadUInt32()
            {
                byte[] bytes = ReadBytes(4);
                return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
            }

            private int ReadInt32()
            {
                return unchecked((int)ReadUInt32());
            }

            private long ReadInt64()
            {
                byte[] bytes = ReadBytes(8);
                ulong value = 0;
                for (int i = 0; i < 8; i++) value = (value << 8) | bytes[i];
                return unchecked((long)value);
            }

            private byte[] ReadBytes(int count)
            {
                if (count < 0) throw new NbtFormatException("Negative NBT byte count.");
                var buffer = new byte[count];
                int offset = 0;
                while (offset < count)
                {
                    int read = _stream.Read(buffer, offset, count - offset);
                    if (read <= 0) throw new NbtFormatException("Unexpected end of NBT stream.");
                    offset += read;
                }

                return buffer;
            }
        }

        private sealed class Writer
        {
            private readonly MemoryStream _stream = new MemoryStream();

            public void WriteRoot(NbtValue root)
            {
                if (root == null) throw new ArgumentNullException("root");
                if (root.Type != NbtTagType.Compound)
                {
                    throw new NbtFormatException("NBT root tag must be a Compound.");
                }

                WriteByte((byte)NbtTagType.Compound);
                WriteString(string.Empty);
                WriteCompound(root, 1);
                if (_stream.Length > MaxUncompressedBytes)
                {
                    throw new NbtFormatException("NBT payload exceeds size limit.");
                }
            }

            public byte[] ToArray()
            {
                return _stream.ToArray();
            }

            private void WritePayload(NbtValue value, int depth)
            {
                if (depth > MaxDepth) throw new NbtFormatException("NBT nesting depth exceeds limit.");
                if (value.Count > MaxCollectionSize) throw new NbtFormatException("NBT collection exceeds size limit.");
                switch (value.Type)
                {
                    case NbtTagType.Byte:
                        WriteByte(unchecked((byte)value.ByteValue));
                        break;
                    case NbtTagType.Short:
                        WriteInt16(value.ShortValue);
                        break;
                    case NbtTagType.Int:
                        WriteInt32(value.IntValue);
                        break;
                    case NbtTagType.Long:
                        WriteInt64(value.LongValue);
                        break;
                    case NbtTagType.Float:
                        WriteUInt32(BitConverter.ToUInt32(BitConverter.GetBytes(value.FloatValue), 0));
                        break;
                    case NbtTagType.Double:
                        WriteInt64(BitConverter.DoubleToInt64Bits(value.DoubleValue));
                        break;
                    case NbtTagType.ByteArray:
                        WriteLength(value.ByteArrayValue.Length);
                        _stream.Write(value.ByteArrayValue, 0, value.ByteArrayValue.Length);
                        break;
                    case NbtTagType.String:
                        WriteString(value.StringValue ?? string.Empty);
                        break;
                    case NbtTagType.List:
                        WriteByte((byte)value.ElementType);
                        WriteLength(value.Items.Count);
                        foreach (NbtValue item in value.Items)
                        {
                            WritePayload(item, depth + 1);
                        }
                        break;
                    case NbtTagType.Compound:
                        WriteCompound(value, depth);
                        break;
                    case NbtTagType.IntArray:
                        WriteLength(value.IntArrayValue.Length);
                        foreach (int item in value.IntArrayValue) WriteInt32(item);
                        break;
                    case NbtTagType.LongArray:
                        WriteLength(value.LongArrayValue.Length);
                        foreach (long item in value.LongArrayValue) WriteInt64(item);
                        break;
                    default:
                        throw new NbtFormatException("Unsupported NBT tag type: " + value.Type);
                }
            }

            private void WriteCompound(NbtValue compound, int depth)
            {
                foreach (var member in compound.Members)
                {
                    WriteByte((byte)member.Value.Type);
                    WriteString(member.Key);
                    WritePayload(member.Value, depth + 1);
                }

                WriteByte(0);
            }

            private void WriteString(string value)
            {
                byte[] bytes = EncodeJavaUtf8(value);
                if (bytes.Length > MaxStringBytes)
                {
                    throw new NbtFormatException("NBT string exceeds length limit.");
                }

                WriteUInt16((ushort)bytes.Length);
                _stream.Write(bytes, 0, bytes.Length);
            }

            private void WriteLength(int value)
            {
                if (value < 0 || value > MaxCollectionSize)
                {
                    throw new NbtFormatException("NBT collection length out of range: " + value);
                }

                WriteInt32(value);
            }

            private void WriteByte(byte value) { _stream.WriteByte(value); }

            private void WriteUInt16(ushort value)
            {
                _stream.WriteByte((byte)(value >> 8));
                _stream.WriteByte((byte)(value & 0xFF));
            }

            private void WriteInt16(short value) { WriteUInt16(unchecked((ushort)value)); }

            private void WriteUInt32(uint value)
            {
                _stream.WriteByte((byte)(value >> 24));
                _stream.WriteByte((byte)(value >> 16));
                _stream.WriteByte((byte)(value >> 8));
                _stream.WriteByte((byte)(value & 0xFF));
            }

            private void WriteInt32(int value) { WriteUInt32(unchecked((uint)value)); }

            private void WriteInt64(long value)
            {
                ulong bits = unchecked((ulong)value);
                for (int i = 7; i >= 0; i--) _stream.WriteByte((byte)(bits >> (i * 8)));
            }
        }

        // Java DataInput/Output 使用改进版 UTF-8：NUL 编码为 C0 80，代理项各编码为 3 字节
        private static byte[] EncodeJavaUtf8(string text)
        {
            using (var output = new MemoryStream())
            {
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c >= '\u0001' && c <= '\u007F')
                    {
                        output.WriteByte((byte)c);
                    }
                    else if (c <= '\u07FF')
                    {
                        output.WriteByte((byte)(0xC0 | (c >> 6)));
                        output.WriteByte((byte)(0x80 | (c & 0x3F)));
                    }
                    else
                    {
                        output.WriteByte((byte)(0xE0 | (c >> 12)));
                        output.WriteByte((byte)(0x80 | ((c >> 6) & 0x3F)));
                        output.WriteByte((byte)(0x80 | (c & 0x3F)));
                    }
                }

                return output.ToArray();
            }
        }

        private static string DecodeJavaUtf8(byte[] bytes)
        {
            var chars = new StringBuilder(bytes.Length);
            int i = 0;
            while (i < bytes.Length)
            {
                byte b = bytes[i++];
                if ((b & 0x80) == 0)
                {
                    chars.Append((char)b);
                }
                else if ((b & 0xE0) == 0xC0)
                {
                    if (i >= bytes.Length || (bytes[i] & 0xC0) != 0x80) throw new NbtFormatException("Invalid modified UTF-8 string.");
                    int value = ((b & 0x1F) << 6) | (bytes[i++] & 0x3F);
                    if (value == 0 && b != 0xC0) throw new NbtFormatException("Invalid modified UTF-8 string.");
                    chars.Append((char)value);
                }
                else if ((b & 0xF0) == 0xE0)
                {
                    if (i + 1 >= bytes.Length || (bytes[i] & 0xC0) != 0x80 || (bytes[i + 1] & 0xC0) != 0x80)
                    {
                        throw new NbtFormatException("Invalid modified UTF-8 string.");
                    }

                    int value = ((b & 0x0F) << 12) | ((bytes[i] & 0x3F) << 6) | (bytes[i + 1] & 0x3F);
                    i += 2;
                    chars.Append((char)value);
                }
                else
                {
                    throw new NbtFormatException("Invalid modified UTF-8 leading byte.");
                }
            }

            return chars.ToString();
        }
    }
}
