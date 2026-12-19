using System;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Json
{
    public class JNodeTests
    {
        [Fact]
        public void ParsesNestedObject()
        {
            JNode node = JNode.Parse("{\"app\":{\"title\":\"MoonLauncher\"}}");

            Assert.Equal(JNodeType.Object, node.Type);
            Assert.Equal("MoonLauncher", node["app"]["title"].AsString());
        }

        [Fact]
        public void ParsesScalars()
        {
            JNode node = JNode.Parse("{\"s\":\"text\",\"n\":42,\"f\":1.5,\"b\":true,\"z\":null}");

            Assert.Equal("text", node["s"].AsString());
            Assert.Equal(42, node["n"].AsNumber());
            Assert.Equal(1.5, node["f"].AsNumber());
            Assert.True(node["b"].AsBool());
            Assert.Equal(JNodeType.Null, node["z"].Type);
        }

        [Fact]
        public void ParsesArray()
        {
            JNode node = JNode.Parse("[1,\"two\",false]");

            Assert.Equal(JNodeType.Array, node.Type);
            Assert.Equal(3, node.Count);
            Assert.Equal(1, node.Get(0).AsNumber());
            Assert.Equal("two", node.Get(1).AsString());
            Assert.False(node.Get(2).AsBool());
        }

        [Fact]
        public void ParsesEscapes()
        {
            JNode node = JNode.Parse("{\"k\":\"a\\nb\\t\\\"c\\\" d\\\\ \\u4e2d\"}");

            Assert.Equal("a\nb\t\"c\" d\\ 中", node["k"].AsString());
        }

        [Fact]
        public void RoundTrips()
        {
            const string text = "{\"a\":[1,2],\"b\":{\"c\":\"x\"}}";

            Assert.Equal(text, JNode.Parse(text).Serialize());
        }

        [Theory]
        [InlineData("")]
        [InlineData("{")]
        [InlineData("{\"a\":}")]
        [InlineData("[1,]")]
        [InlineData("nope")]
        [InlineData("1 2")]
        public void RejectsInvalidInput(string text)
        {
            Assert.Throws<FormatException>(() => JNode.Parse(text));
        }

        [Fact]
        public void MissingKeyReturnsNull()
        {
            JNode node = JNode.Parse("{\"a\":1}");

            Assert.Null(node["missing"]);
        }

        [Fact]
        public void FactoriesBuildSerializableTree()
        {
            var root = JNode.CreateObject();
            root["name"] = JNode.CreateString("moon");
            root["count"] = JNode.CreateNumber(3);
            root["enabled"] = JNode.CreateBool(true);
            root["extra"] = JNode.CreateNull();
            var items = JNode.CreateArray();
            items.Add(JNode.CreateNumber(1));
            items.Add(JNode.CreateNumber(2));
            root["items"] = items;

            JNode parsed = JNode.Parse(root.Serialize());

            Assert.Equal("moon", parsed["name"].AsString());
            Assert.Equal(3, parsed["count"].AsNumber());
            Assert.True(parsed["enabled"].AsBool());
            Assert.Equal(JNodeType.Null, parsed["extra"].Type);
            Assert.Equal(2, parsed["items"].Count);
            Assert.Equal(2, parsed["items"].Get(1).AsNumber());
        }

        [Fact]
        public void RemoveDeletesObjectKey()
        {
            JNode node = JNode.Parse("{\"a\":1,\"b\":2}");

            Assert.True(node.Remove("a"));
            Assert.False(node.Remove("a"));
            Assert.Single(node.Properties());
        }

        [Fact]
        public void AddOnNonArrayThrows()
        {
            Assert.Throws<InvalidOperationException>(() => JNode.CreateObject().Add(JNode.CreateNull()));
        }

        [Fact]
        public void DeepNestingBeyondMaxDepthThrowsFormatExceptionOnParseAndSerialize()
        {
            string atLimit = new string('[', JNode.MaxDepth) + "1" + new string(']', JNode.MaxDepth);
            JNode valid = JNode.Parse(atLimit);
            Assert.Equal(atLimit, valid.Serialize());

            string tooDeepArray = new string('[', JNode.MaxDepth + 1) + "1" + new string(']', JNode.MaxDepth + 1);
            Assert.Throws<FormatException>(() => JNode.Parse(tooDeepArray));

            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < JNode.MaxDepth + 1; i++)
            {
                builder.Append("{\"a\":");
            }

            builder.Append('1');
            for (int i = 0; i < JNode.MaxDepth + 1; i++)
            {
                builder.Append('}');
            }

            Assert.Throws<FormatException>(() => JNode.Parse(builder.ToString()));

            JNode root = JNode.CreateArray();
            JNode cursor = root;
            for (int i = 0; i < JNode.MaxDepth; i++)
            {
                JNode child = JNode.CreateArray();
                cursor.Add(child);
                cursor = child;
            }

            Assert.Throws<FormatException>(() => root.Serialize());
        }
    }
}
