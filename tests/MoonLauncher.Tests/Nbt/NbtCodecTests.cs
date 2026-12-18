using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using MoonLauncher.Core.Nbt;
using Xunit;

namespace MoonLauncher.Tests.Nbt
{
    public sealed class NbtCodecTests
    {
        [Fact]
        public void RoundTripsAllSupportedTagTypesAndPreservesOrder()
        {
            var root = NbtValue.CreateCompound();
            root["byte"] = NbtValue.CreateByte(-42);
            root["short"] = NbtValue.CreateShort(-1234);
            root["int"] = NbtValue.CreateInt(123456789);
            root["long"] = NbtValue.CreateLong(987654321012345678L);
            root["float"] = NbtValue.CreateFloat(3.5f);
            root["double"] = NbtValue.CreateDouble(-0.125);
            root["byteArray"] = NbtValue.CreateByteArray(new byte[] { 0, 1, 127, 255 });
            root["intArray"] = NbtValue.CreateIntArray(new[] { 1, -2, int.MaxValue });
            root["longArray"] = NbtValue.CreateLongArray(new[] { long.MinValue, 0L, long.MaxValue });
            root["string"] = NbtValue.CreateString("世界 🌍 \0");
            root["emptyString"] = NbtValue.CreateString(string.Empty);

            var nested = NbtValue.CreateCompound();
            nested["flag"] = NbtValue.CreateByte(1);
            root["compound"] = nested;

            var list = NbtValue.CreateList(NbtTagType.String);
            list.Add(NbtValue.CreateString("alpha"));
            list.Add(NbtValue.CreateString("beta"));
            root["list"] = list;

            root["emptyList"] = NbtValue.CreateList(NbtTagType.Compound);

            byte[] encoded = NbtCodec.Write(root);
            NbtValue decoded = NbtCodec.Read(encoded);

            Assert.Equal(encoded, NbtCodec.Write(decoded));
            Assert.Equal(14, decoded.Count);
            Assert.Equal("世界 🌍 \0", decoded["string"].StringValue);
            Assert.Equal(4, decoded["byteArray"].ByteArrayValue.Length);
            Assert.Equal(-2, decoded["intArray"].IntArrayValue[1]);
            Assert.Equal(long.MaxValue, decoded["longArray"].LongArrayValue[2]);
            Assert.Equal("beta", decoded["list"].Items[1].StringValue);
            Assert.Equal(NbtTagType.Compound, decoded["emptyList"].ElementType);

            // 修改中间字段不改变其余字段顺序
            decoded["int"] = NbtValue.CreateInt(42);
            Assert.Equal("int", decoded.Members[2].Key);
            Assert.Equal(42, decoded["int"].IntValue);
        }

        [Fact]
        public void GzipRoundTripReadsJavaModifiedUtf8()
        {
            var root = NbtValue.CreateCompound();
            var data = NbtValue.CreateCompound();
            data["LevelName"] = NbtValue.CreateString("我的存档");
            data["Version"] = NbtValue.CreateCompound();
            data["Version"]["Name"] = NbtValue.CreateString("1.20.1");
            root["Data"] = data;

            byte[] gz = NbtCodec.WriteGzip(root);
            NbtValue read = NbtCodec.ReadGzip(gz);
            Assert.Equal("我的存档", read["Data"]["LevelName"].StringValue);
            Assert.Equal("1.20.1", read["Data"]["Version"]["Name"].StringValue);

            // 手工构造 Java writeUTF 编码的 NUL（C0 80）与代理对（ED A0 BD ED B8 8D = 😍）
            var ms = new MemoryStream();
            ms.WriteByte(10); ms.Write(new byte[] { 0, 0 });
            ms.WriteByte(8); ms.Write(new byte[] { 0, 1 }); ms.WriteByte((byte)'s');
            byte[] javaUtf = { 0xC0, 0x80, 0xED, 0xA0, 0xBD, 0xED, 0xB8, 0x8D };
            ms.WriteByte((byte)(javaUtf.Length >> 8)); ms.WriteByte((byte)javaUtf.Length);
            ms.Write(javaUtf, 0, javaUtf.Length);
            ms.WriteByte(0);
            NbtValue javaRead = NbtCodec.Read(ms.ToArray());
            Assert.Equal("\0😍", javaRead["s"].StringValue);
        }

        [Theory]
        [InlineData(new byte[0])]
        [InlineData(new byte[] { 10, 0, 0, 8, 0, 1 })] // 截断的字符串名
        [InlineData(new byte[] { 1, 0, 1, (byte)'x', 1 })] // 根标签不是 Compound
        [InlineData(new byte[] { 10, 0, 0, 99, 0, 0 })] // 未知标签类型
        [InlineData(new byte[] { 10, 0, 0, 7, 0, 1, (byte)'a', 0x7F, 0xFF, 0xFF, 0xFF })] // 超大数组长度
        [InlineData(new byte[] { 10, 0, 0, 9, 0, 1, (byte)'l', 99, 0, 0, 0, 1 })] // 非法列表元素类型
        [InlineData(new byte[] { 10, 0, 0, 9, 0, 1, (byte)'l', 99, 0, 0, 0, 0 })] // 空列表非法元素类型
        [InlineData(new byte[] { 10, 0, 0, 3, 0, 1, (byte)'a', 0, 0, 0, 1, 0, 0, 0, 2, 0, 0 })] // 重复键后无结束
        public void RejectsMalformedInputs(byte[] bytes)
        {
            Assert.Throws<NbtFormatException>(() => NbtCodec.Read(bytes));
        }

        [Fact]
        public void RejectsExcessiveDepthCollectionAndDecompressionBomb()
        {
            var root = NbtValue.CreateCompound();
            NbtValue cursor = root;
            for (int i = 0; i < NbtCodec.MaxDepth + 2; i++)
            {
                var child = NbtValue.CreateCompound();
                cursor["child"] = child;
                cursor = child;
            }

            Assert.Throws<NbtFormatException>(() => NbtCodec.Write(root));

            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionLevel.Fastest))
                {
                    byte[] chunk = new byte[65536];
                    for (int i = 0; i < (NbtCodec.MaxUncompressedBytes / chunk.Length) + 1; i++)
                    {
                        gzip.Write(chunk, 0, chunk.Length);
                    }
                }

                Assert.Throws<NbtFormatException>(() => NbtCodec.ReadGzip(output.ToArray()));
            }
        }

        [Fact]
        public void RejectsCorruptedGzipAndTrailingBytes()
        {
            Assert.Throws<InvalidDataException>(() => NbtCodec.ReadGzip(new byte[] { 1, 2, 3, 4 }));
            Assert.Throws<NbtFormatException>(() => NbtCodec.Read(new byte[] { 10, 0, 0, 0, 99 }));
        }

        [Fact]
        public void LargeCompoundWithManyKeysRoundTripsLinearlyAndSupportsRemoval()
        {
            var root = NbtValue.CreateCompound();
            for (int i = 0; i < 4000; i++)
            {
                root.Add("k" + i, NbtValue.CreateInt(i));
            }

            Assert.True(root.Remove("k0"));
            Assert.Equal(3999, root.Count);
            Assert.Equal(3999, root["k3999"].IntValue);

            byte[] encoded = NbtCodec.Write(root);
            NbtValue decoded = NbtCodec.Read(encoded);
            Assert.Equal(3999, decoded.Count);
            Assert.Equal(1, decoded["k1"].IntValue);
            Assert.Equal(3999, decoded["k3999"].IntValue);
        }
    }
}
