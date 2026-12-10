using System;
using System.IO;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class VersionInfoTests : IDisposable
    {
        private readonly string _dir;

        public VersionInfoTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-vinfo-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void ReadsModernFieldsFromJson()
        {
            JNodeBuild(
                "1.20.1",
                "{"
                + "\"id\":\"1.20.1\",\"type\":\"release\","
                + "\"mainClass\":\"net.minecraft.client.main.Main\","
                + "\"releaseTime\":\"2023-06-12T17:00:00+00:00\","
                + "\"javaVersion\":{\"component\":\"java-runtime-gamma\",\"majorVersion\":21},"
                + "\"assetIndex\":{\"id\":\"5\"},"
                + "\"arguments\":{\"game\":[\"--demo\"],\"jvm\":[\"-Xmx2G\"]}"
                + "}");

            var info = VersionInfo.Load(_dir, "1.20.1");

            Assert.Equal("net.minecraft.client.main.Main", info.MainClass);
            Assert.Equal("release", info.Type);
            Assert.Equal("5", info.AssetsId);
            Assert.Equal(21, info.JavaMajor);
            Assert.Equal("java-runtime-gamma", info.JavaComponent);
            Assert.False(info.UsesLegacyArguments);
            Assert.Single(info.Chain);
            Assert.Empty(info.Libraries);
        }

        [Fact]
        public void LegacyVersionsExposeMinecraftArguments()
        {
            JNodeBuild(
                "1.5.2",
                "{\"id\":\"1.5.2\",\"mainClass\":\"net.minecraft.client.Minecraft\","
                + "\"minecraftArguments\":\"--session ${session} --gameDir ${game_directory}\","
                + "\"releaseTime\":\"2013-04-30T00:00:00+00:00\"}");

            var info = VersionInfo.Load(_dir, "1.5.2");

            Assert.True(info.UsesLegacyArguments);
            Assert.Contains("--session", info.LegacyArguments);
            Assert.Equal(8, info.JavaMajor);
        }

        [Fact]
        public void InheritsFromChainMergesChildOverParent()
        {
            JNodeBuild(
                "1.20.1",
                "{\"id\":\"1.20.1\",\"mainClass\":\"parent.Main\",\"libraries\":[{\"name\":\"com.a:x:1\"}],"
                + "\"arguments\":{\"game\":[\"--parent\"],\"jvm\":[\"-p\"]}}");
            JNodeBuild(
                "1.20.1-fabric0.15.0",
                "{\"id\":\"1.20.1-fabric0.15.0\",\"inheritsFrom\":\"1.20.1\",\"mainClass\":\"child.Main\","
                + "\"libraries\":[{\"name\":\"com.b:y:1\"},{\"name\":\"com.a:x:1\"}],"
                + "\"arguments\":{\"game\":[\"--child\"]}}");

            var info = VersionInfo.Load(_dir, "1.20.1-fabric0.15.0");

            Assert.Equal("child.Main", info.MainClass);
            Assert.Equal(2, info.Chain.Count);
            Assert.Equal("1.20.1-fabric0.15.0", info.Chain[0]);
            Assert.Equal("1.20.1", info.Chain[1]);
            Assert.Equal(2, info.Libraries.Count);
            Assert.Equal("com.b:y:1", info.Libraries[0].Name);
            Assert.Equal("com.a:x:1", info.Libraries[1].Name);

            var game = info.Arguments["game"];
            Assert.Equal(2, game.Count);
            Assert.Equal("--child", game.Get(0).AsString());
            Assert.Equal("--parent", game.Get(1).AsString());
            Assert.Equal(1, info.Arguments["jvm"].Count);
        }

        [Fact]
        public void RulesFilterLibrariesDuringCollection()
        {
            string otherOs = PlatformInfo.IsWindows ? "osx" : "windows";
            JNodeBuild(
                "1.20.1",
                "{\"id\":\"1.20.1\",\"libraries\":["
                + "{\"name\":\"com.a:x:1\"},"
                + "{\"name\":\"com.b:y:1\",\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"" + otherOs + "\"}}]}"
                + "]}");

            var info = VersionInfo.Load(_dir, "1.20.1");

            Assert.Single(info.Libraries);
            Assert.Equal("com.a:x:1", info.Libraries[0].Name);
        }

        [Fact]
        public void NativeLibrariesAreMarkedButNotExcluded()
        {
            string osName = LaunchRules.CurrentOsName;
            JNodeBuild(
                "1.20.1",
                "{\"id\":\"1.20.1\",\"libraries\":["
                + "{\"name\":\"org.lwjgl:lwjgl:3.3.1:natives-" + (PlatformInfo.IsMac ? "macos" : osName) + "\"}"
                + "]}");

            var info = VersionInfo.Load(_dir, "1.20.1");

            Assert.Single(info.Libraries);
            Assert.True(info.Libraries[0].IsNative);
            Assert.False(info.Libraries[0].IsLegacyNative);
        }

        [Fact]
        public void ForeignArchNativeIsExcludedFromClasspath()
        {
            string osToken = PlatformInfo.IsWindows ? "windows" : PlatformInfo.IsMac ? "macos" : "linux";
            string otherArch = PlatformInfo.Arch == "arm64" ? "x64" : "arm64";
            JNodeBuild(
                "1.20.1",
                "{\"id\":\"1.20.1\",\"libraries\":["
                + "{\"name\":\"org.lwjgl:lwjgl:3.4.3:natives-" + osToken + "-" + otherArch + "\"}"
                + "]}");

            var info = VersionInfo.Load(_dir, "1.20.1");
            Library native = Assert.Single(info.Libraries);

            Assert.True(native.IsNative);
            Assert.False(native.IsNativeForCurrentPlatform);
        }

        [Fact]
        public void CyclicInheritanceThrowsWithoutMutatingChildJson()
        {
            var child = MoonLauncher.Core.Json.JNode.Parse("{\"id\":\"child\",\"inheritsFrom\":\"child\",\"mainClass\":\"child.Main\"}");

            Assert.Throws<FormatException>(() => VersionInfo.LoadWithChild(_dir, "child", child));

            Assert.Equal("child", child["inheritsFrom"].AsString());
            Assert.Equal("child.Main", child["mainClass"].AsString());
        }

        [Fact]
        public void InheritedLoadDoesNotMutateChildJson()
        {
            JNodeBuild("parent", "{\"id\":\"parent\",\"mainClass\":\"parent.Main\"}");
            var child = MoonLauncher.Core.Json.JNode.Parse("{\"id\":\"child\",\"inheritsFrom\":\"parent\"}");

            VersionInfo info = VersionInfo.LoadWithChild(_dir, "child", child);

            Assert.Equal("parent.Main", info.MainClass);
            Assert.Equal("parent", child["inheritsFrom"].AsString());
            Assert.Null(info.Json["inheritsFrom"]);
        }

        [Fact]
        public void MissingOwnJsonThrows()
        {
            var error = Assert.Throws<FileNotFoundException>(() => VersionInfo.Load(_dir, "no-such"));

            Assert.Equal("no-such", Path.GetFileNameWithoutExtension(error.FileName));
        }

        [Fact]
        public void MissingParentJsonThrows()
        {
            JNodeBuild("child", "{\"id\":\"child\",\"inheritsFrom\":\"ghost-parent\"}");

            Assert.Throws<FileNotFoundException>(() => VersionInfo.Load(_dir, "child"));
        }

        private void JNodeBuild(string id, string json)
        {
            string dir = Path.Combine(_dir, id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, id + ".json"), json);
        }
    }
}
