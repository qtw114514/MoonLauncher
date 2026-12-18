using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class LaunchServiceTests : IDisposable
    {
        // 路径带空格：引号成组与 QuoteArg 的覆盖
        private readonly string _gameDir;

        public LaunchServiceTests()
        {
            _gameDir = Path.Combine(Path.GetTempPath(), "ml launch " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_gameDir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_gameDir, true);
            }
            catch
            {
            }
        }

        private sealed class FakeSession : IGameSession
        {
            public string PlayerName
            {
                get { return "TestUser"; }
            }

            public string Uuid
            {
                get { return "12345678-1234-1234-1234-1234567890ab"; }
            }

            public string AccessToken { get; set; } = "secret-token";

            public string UserType
            {
                get { return "msa"; }
            }

            public string Xuid
            {
                get { return "xuid-1"; }
            }
        }

        private sealed class ExternalSession : IGameSession, IAuthServerSession
        {
            public string PlayerName
            {
                get { return "SkinUser"; }
            }

            public string Uuid
            {
                get { return "12345678-1234-1234-1234-1234567890ab"; }
            }

            public string AccessToken
            {
                get { return "ygg-token"; }
            }

            public string UserType
            {
                get { return "yggdrasil"; }
            }

            public string Xuid
            {
                get { return null; }
            }

            public string AuthServerUrl
            {
                get { return "https://littleskin.cn/api/yggdrasil"; }
            }
        }

        private sealed class UnusedHttp : MoonLauncher.Core.Http.IHttpClient
        {
            public Task<MoonLauncher.Core.Http.RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, System.Threading.CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, System.Threading.CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, System.Threading.CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url, System.Threading.CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> GetBytesAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> GetBytesAsync(string url, System.Threading.CancellationToken cancellationToken)
            {
                return GetBytesAsync(url);
            }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, System.Threading.CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, System.Threading.CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, System.Threading.CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }
        }

        [Fact]
        public void ExternalSessionGetsJavaagentArgument()
        {
            string json = "{"
                + "\"id\":\"1.12.2-demo\",\"type\":\"release\","
                + "\"mainClass\":\"net.minecraft.client.main.Main\",\"assets\":\"1.12\","
                + "\"minecraftArguments\":\"--username ${auth_player_name}\","
                + "\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("1.12.2-demo", JNode.Parse(json));

            string agentDir = Path.Combine(_gameDir, "authlib-injector");
            Directory.CreateDirectory(agentDir);
            string jar = Path.Combine(agentDir, "authlib-injector-1.2.8.jar");
            File.WriteAllText(jar, "jar");

            var service = new LaunchService(_gameDir);
            service.AuthlibInjector = new AuthlibInjector(new UnusedHttp(), new MoonLauncher.Core.Http.Downloader(new UnusedHttp(), null), _gameDir);

            List<string> args = service.BuildArguments(info, new ExternalSession(), new LaunchOptions());
            Assert.Contains("-javaagent:" + jar + "=https://littleskin.cn/api/yggdrasil", args);

            // 非外置会话不加 javaagent
            args = service.BuildArguments(info, new FakeSession(), new LaunchOptions());
            Assert.DoesNotContain(args, a => a.StartsWith("-javaagent:", StringComparison.Ordinal));
        }

        [Fact]
        public void OfflineSessionMatchesJavaOfflineUuidAlgorithm()
        {
            var session = new OfflineGameSession("Steve");

            Assert.Equal("legacy", session.UserType);
            Assert.Equal("0", session.AccessToken);
            Assert.Null(session.Xuid);
            Assert.Matches("^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$", session.Uuid);
            Assert.Equal(session.Uuid, new OfflineGameSession("Steve").Uuid);
            Assert.NotEqual(session.Uuid, new OfflineGameSession("Alex").Uuid);

            // 与独立的 MD5 实现对照（Java nameUUIDFromBytes：MD5 + version 3 + variant 位）
            byte[] hash;
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                hash = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:Steve"));
            }

            hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
            hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
            var expected = new StringBuilder();
            for (int i = 0; i < hash.Length; i++)
            {
                if (i == 4 || i == 6 || i == 8 || i == 10)
                {
                    expected.Append('-');
                }

                expected.Append(hash[i].ToString("x2"));
            }

            Assert.Equal(expected.ToString(), session.Uuid);
        }

        [Fact]
        public void BuildsNewFormatArgumentsWithPlaceholdersRulesAndClasspathOrder()
        {
            string libAPath = "com/example/liba/1.0/liba-1.0.jar";
            string libBPath = "com/example/libb/1.0/libb-1.0.jar";
            string json = "{"
                + "\"id\":\"1.20.1-demo\",\"type\":\"release\","
                + "\"mainClass\":\"net.minecraft.client.main.Main\",\"assets\":\"5\","
                + "\"libraries\":["
                + "{\"name\":\"com.example:liba:1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + libAPath + "\",\"url\":\"https://libraries.minecraft.net/" + libAPath + "\"}}},"
                + "{\"name\":\"com.example:libb:1.0\",\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"" + LaunchRules.CurrentOsName + "\"}}],\"downloads\":{\"artifact\":{\"path\":\"" + libBPath + "\",\"url\":\"https://libraries.minecraft.net/" + libBPath + "\"}}},"
                + "{\"name\":\"com.example:otheros:1.0\",\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"" + (LaunchRules.CurrentOsName == "windows" ? "linux" : "windows") + "\"}}],\"downloads\":{\"artifact\":{\"path\":\"com/example/otheros/1.0/otheros-1.0.jar\",\"url\":\"https://libraries.minecraft.net/com/example/otheros/1.0/otheros-1.0.jar\"}}}"
                + "],"
                + "\"arguments\":{"
                + "\"jvm\":["
                + "\"-Djava.library.path=${natives_directory}\","
                + "{\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"windows\"}}],\"value\":\"-Dwin.flag=1\"},"
                + "{\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"linux\"}}],\"value\":\"-Dlinux.flag=1\"},"
                + "\"-cp\",\"${classpath}\"],"
                + "\"game\":["
                + "\"--username\",\"${auth_player_name}\","
                + "\"--uuid\",\"${auth_uuid}\","
                + "\"--token\",\"${auth_access_token}\","
                + "\"--xuid\",\"${auth_xuid}\","
                + "\"--type\",\"${user_type}\","
                + "\"--props\",\"${user_properties}\","
                + "\"--assets\",\"${assets_index_name}\","
                + "\"--gameDir\",\"${game_directory}\","
                + "\"--unknown\",\"${no_such_variable}\","
                + "{\"rules\":[{\"action\":\"allow\",\"features\":{\"has_custom_resolution\":true}}],\"value\":[\"--width\",\"${resolution_width}\"]},"
                + "{\"rules\":[{\"action\":\"allow\",\"features\":{\"is_demo_user\":true}}],\"value\":\"--demo\"}"
                + "]}}";
            VersionInfo info = VersionInfo.FromJson("1.20.1-demo", JNode.Parse(json));
            Directory.CreateDirectory(Path.Combine(_gameDir, "versions", "1.20.1-demo"));
            File.WriteAllText(Path.Combine(_gameDir, "versions", "1.20.1-demo", "1.20.1-demo.jar"), "jar");

            var service = new LaunchService(_gameDir);
            var options = new LaunchOptions { WindowWidth = 1280, WindowHeight = 720 };
            List<string> args = service.BuildArguments(info, new FakeSession(), options);

            string nativesDir = Path.Combine(_gameDir, "versions", "1.20.1-demo", "natives-" + LaunchRules.CurrentOsName);
            string libA = Path.Combine(_gameDir, "libraries", libAPath.Replace('/', Path.DirectorySeparatorChar));
            string libB = Path.Combine(_gameDir, "libraries", libBPath.Replace('/', Path.DirectorySeparatorChar));
            string versionJar = Path.Combine(_gameDir, "versions", "1.20.1-demo", "1.20.1-demo.jar");
            string classpath = string.Join(Path.PathSeparator.ToString(), new[] { libA, libB, versionJar });
            string osFlag = PlatformInfo.IsWindows ? "-Dwin.flag=1" : (PlatformInfo.IsLinux ? "-Dlinux.flag=1" : null);

            var expected = new List<string>
            {
                "-Xmx4096m",
                "-XX:+UnlockExperimentalVMOptions",
                "-XX:+UseG1GC",
                "-Dfile.encoding=UTF-8",
                "-Djava.library.path=" + nativesDir,
            };
            if (osFlag != null)
            {
                expected.Add(osFlag);
            }

            expected.AddRange(new[]
            {
                "-cp",
                classpath,
                "net.minecraft.client.main.Main",
                "--username", "TestUser",
                "--uuid", "12345678-1234-1234-1234-1234567890ab",
                "--token", "secret-token",
                "--xuid", "xuid-1",
                "--type", "msa",
                "--props", "{}",
                "--assets", "5",
                "--gameDir", _gameDir,
                "--unknown", "${no_such_variable}",
                "--width", "1280",
            });

            Assert.Equal(expected, args);
        }

        [Fact]
        public void BuildsLegacyArgumentsBySplittingMinecraftArgumentsWithQuotes()
        {
            string json = "{"
                + "\"id\":\"1.12.2-demo\",\"type\":\"release\","
                + "\"mainClass\":\"net.minecraft.client.main.Main\",\"assets\":\"legacy\","
                + "\"minecraftArguments\":\"--username ${auth_player_name} --gameDir \\\"${game_directory}\\\" --assetsDir ${assets_root} --version ${version_name} --tweakClass abc.A\","
                + "\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("1.12.2-demo", JNode.Parse(json));

            var service = new LaunchService(_gameDir);
            var options = new LaunchOptions { WindowWidth = 854, WindowHeight = 480 };
            List<string> args = service.BuildArguments(info, new OfflineGameSession("Old"), options);

            Assert.Equal("-Xmx4096m", args[0]);
            Assert.Contains("-Dfile.encoding=UTF-8", args);
            Assert.Contains("-Dminecraft.launcher.brand=MoonLauncher", args);

            int cp = args.IndexOf("-cp");
            Assert.True(cp > 0);
            // 带空格的游戏目录必须是一个参数（引号成组）
            int gameDirIndex = args.IndexOf("--gameDir");
            Assert.Equal(_gameDir, args[gameDirIndex + 1]);
            Assert.Equal("1.12.2-demo", args[args.IndexOf("--version") + 1]);
            Assert.Equal("Old", args[args.IndexOf("--username") + 1]);
            // 原版参数里没有 --width，按设置补
            Assert.Equal("--width", args[args.Count - 4]);
            Assert.Equal("854", args[args.Count - 3]);
            Assert.Equal("--height", args[args.Count - 2]);
            Assert.Equal("480", args[args.Count - 1]);
            // classpath 不含库时仅剩版本 jar 占位逻辑：此处无 jar 文件，classpath 为空串但仍占一个参数
            Assert.Equal(string.Empty, args[cp + 1]);
        }

        [Fact]
        public void AppendsFullscreenInsteadOfResolutionWhenFullscreenEnabled()
        {
            string json = "{\"id\":\"a\",\"mainClass\":\"M\",\"minecraftArguments\":\"--x 1\",\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("a", JNode.Parse(json));
            var service = new LaunchService(_gameDir);

            List<string> args = service.BuildArguments(info, new OfflineGameSession("P"), new LaunchOptions { Fullscreen = true, WindowWidth = 100, WindowHeight = 100 });

            Assert.Equal("--fullscreen", args[args.Count - 1]);
            Assert.DoesNotContain("--width", args);
        }

        [Fact]
        public void ExtraArgsAndCustomMemoryAreInsertedInOrder()
        {
            string json = "{\"id\":\"a\",\"mainClass\":\"M\",\"minecraftArguments\":\"\",\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("a", JNode.Parse(json));
            var service = new LaunchService(_gameDir);

            List<string> args = service.BuildArguments(
                info,
                new OfflineGameSession("P"),
                new LaunchOptions { MemoryMb = 2048, ExtraJvmArgs = "-XX:+UseShenandoahGC --add-opens java.base/java.lang=ALL-UNNAMED", ExtraGameArgs = "--server example.com" });

            Assert.Equal("-Xmx2048m", args[0]);
            Assert.DoesNotContain("-XX:+UseG1GC", args);
            Assert.Single(args, a => a.StartsWith("-XX:+Use", StringComparison.Ordinal) && a.EndsWith("GC", StringComparison.Ordinal));
            int userJvm = args.IndexOf("-XX:+UseShenandoahGC");
            Assert.True(userJvm > args.IndexOf("-Dfile.encoding=UTF-8"));
            Assert.Equal("--add-opens", args[userJvm + 1]);
            Assert.Equal("java.base/java.lang=ALL-UNNAMED", args[userJvm + 2]);
            Assert.Equal("--server", args[args.Count - 2]);
            Assert.Equal("example.com", args[args.Count - 1]);
        }

        [Fact]
        public void LaunchUsesInjectedSettingsBeforeDelayedSave()
        {
            string json = "{\"id\":\"isolated\",\"mainClass\":\"M\",\"minecraftArguments\":\"--gameDir ${game_directory}\",\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("isolated", JNode.Parse(json));
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "settings.json"));
            settings.Set("launch.isolation", "all");
            var service = new LaunchService(_gameDir, settings);

            List<string> args = service.BuildArguments(info, new OfflineGameSession("Player"), new LaunchOptions());

            Assert.Equal(Path.Combine(_gameDir, "versions", "isolated"), args[args.IndexOf("--gameDir") + 1]);
            Assert.False(File.Exists(Path.Combine(_gameDir, "settings.json")));
        }

        [Fact]
        public void BuildStartInfoProducesCompleteCommandLineSnapshot()
        {
            string json = "{"
                + "\"id\":\"1.20.1-cmd\",\"type\":\"release\",\"mainClass\":\"MainClass\","
                + "\"minecraftArguments\":\"--username ${auth_player_name} --token ${auth_access_token}\","
                + "\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("1.20.1-cmd", JNode.Parse(json));
            Directory.CreateDirectory(Path.Combine(_gameDir, "versions", "1.20.1-cmd"));
            File.WriteAllText(Path.Combine(_gameDir, "versions", "1.20.1-cmd", "1.20.1-cmd.jar"), "jar");
            string javaPath = Path.Combine(_gameDir, "java home", "javaw.exe");

            var service = new LaunchService(_gameDir);
            ProcessStartInfo startInfo = service.BuildStartInfo(info, new FakeSession(), javaPath, new LaunchOptions());

            Assert.Equal(javaPath, startInfo.FileName);
            Assert.Equal(_gameDir, startInfo.WorkingDirectory);
            Assert.False(startInfo.UseShellExecute);
            Assert.True(startInfo.RedirectStandardOutput);
            Assert.True(startInfo.RedirectStandardError);
            Assert.False(startInfo.EnvironmentVariables.ContainsKey("_JAVA_OPTIONS"));

            string versionJar = Path.Combine(_gameDir, "versions", "1.20.1-cmd", "1.20.1-cmd.jar");
            string nativesDir = Path.Combine(_gameDir, "versions", "1.20.1-cmd", "natives-" + LaunchRules.CurrentOsName);
            string expected = "\"" + javaPath + "\" "
                + "-Xmx4096m -XX:+UnlockExperimentalVMOptions -XX:+UseG1GC -Dfile.encoding=UTF-8 "
                + Quote("-Djava.library.path=" + nativesDir) + " "
                + "-Dminecraft.launcher.brand=MoonLauncher "
                + "-Dminecraft.launcher.version=" + typeof(LaunchService).Assembly.GetName().Version + " "
                + "-cp " + Quote(versionJar) + " MainClass --username TestUser --token secret-token";

            // 快照断言：命令行逐字一致（路径含空格处带引号）
            Assert.Equal(expected, "\"" + startInfo.FileName + "\" " + startInfo.Arguments);
        }

        [Fact]
        public void ForgeOptiFineClasspathPlacesVanillaJarBeforeOptiFineLibrary()
        {
            WriteChainVersion("1.8.9", "{\"id\":\"1.8.9\",\"mainClass\":\"net.minecraft.client.main.Main\",\"minecraftArguments\":\"--username ${auth_player_name}\"}");
            WriteChainVersion("1.8.9-forge", "{\"id\":\"1.8.9-forge\",\"inheritsFrom\":\"1.8.9\",\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.8.9-11.15.1.1764\"}]}");
            WriteChainVersion("1.8.9-forge-optifine", "{\"id\":\"1.8.9-forge-optifine\",\"inheritsFrom\":\"1.8.9-forge\",\"libraries\":[{\"name\":\"optifine:OptiFine:1.8.9_HD_U_H5\"}]}");
            var repo = new GameRepo(_gameDir);
            VersionInfo info = VersionInfo.Load(repo.VersionsDir, "1.8.9-forge-optifine");

            List<string> args = new LaunchService(_gameDir).BuildArguments(info, new FakeSession(), new LaunchOptions());
            int cpIndex = args.IndexOf("-cp");
            string[] entries = args[cpIndex + 1].Split(Path.PathSeparator);

            int vanillaIndex = Array.IndexOf(entries, repo.VersionJarPath("1.8.9"));
            int optiFineIndex = Array.FindIndex(entries, e => e.IndexOf("OptiFine-1.8.9_HD_U_H5.jar", StringComparison.Ordinal) >= 0);
            int forgeIndex = Array.FindIndex(entries, e => e.IndexOf("forge-1.8.9-11.15.1.1764.jar", StringComparison.Ordinal) >= 0);
            Assert.True(vanillaIndex >= 0 && optiFineIndex >= 0 && forgeIndex >= 0);
            Assert.True(forgeIndex < vanillaIndex && vanillaIndex < optiFineIndex && optiFineIndex == entries.Length - 1,
                "OptiFine 需排在原版 jar 与 Forge 依赖（如已签名的 vecmath）之后，避免类路径抢先加载未签名副本");
        }

        [Fact]
        public void RulesRespectOsArchAndFalseFeatureConditions()
        {
            string json = "{"
                + "\"id\":\"26.4\",\"mainClass\":\"Main\",\"libraries\":[],"
                + "\"arguments\":{"
                + "\"jvm\":["
                + "{\"rules\":[{\"action\":\"allow\",\"os\":{\"arch\":\"x86\"}}],\"value\":\"-Xss1M\"},"
                + "{\"rules\":[{\"action\":\"allow\",\"features\":{\"has_custom_resolution\":false}}],\"value\":\"-DnoCustomRes=true\"}"
                + "],"
                + "\"game\":[]"
                + "}}";
            VersionInfo info = VersionInfo.FromJson("26.4", JNode.Parse(json));
            var service = new LaunchService(_gameDir);

            List<string> defaultArgs = service.BuildArguments(info, new FakeSession(), new LaunchOptions());
            if (MoonLauncher.Core.Platform.PlatformInfo.Arch != "x86")
            {
                Assert.DoesNotContain("-Xss1M", defaultArgs);
            }

            Assert.Contains("-DnoCustomRes=true", defaultArgs);

            List<string> customResArgs = service.BuildArguments(info, new FakeSession(), new LaunchOptions { WindowWidth = 1280, WindowHeight = 720 });
            Assert.DoesNotContain("-DnoCustomRes=true", customResArgs);
        }

        [Fact]
        public void RemoteFileRejectsTraversalAndRootedPaths()
        {
            string root = Path.Combine(_gameDir, "libraries");
            Assert.Throws<InvalidDataException>(() => RemoteFile.CombineLibrariesPath(root, "../../evil.jar"));
            Assert.Throws<InvalidDataException>(() => RemoteFile.CombineLibrariesPath(root, Path.Combine(root, "abs.jar")));
        }

        [Fact]
        public void VersionInfoRejectsNonObjectParentJsonAndParsesReleaseTimeInUtc()
        {
            WriteChainVersion("bad-parent", "[]");
            WriteChainVersion("child", "{\"id\":\"child\",\"inheritsFrom\":\"bad-parent\"}");
            var repo = new GameRepo(_gameDir);

            Assert.Throws<FormatException>(() => VersionInfo.Load(repo.VersionsDir, "child"));

            VersionInfo utcInfo = VersionInfo.FromJson("t", JNode.Parse("{\"id\":\"t\",\"releaseTime\":\"2024-04-01T00:00:00+00:00\"}"));
            Assert.Equal(DateTimeKind.Utc, utcInfo.ReleaseTime.Kind);
            Assert.Equal(new DateTime(2024, 4, 1, 0, 0, 0, DateTimeKind.Utc), utcInfo.ReleaseTime);
        }

        private void WriteChainVersion(string id, string json)
        {
            string dir = Path.Combine(_gameDir, "versions", id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, id + ".json"), json);
            File.WriteAllText(Path.Combine(dir, id + ".jar"), "jar");
        }


        [Fact]
        public void ModernArgumentsSubstituteClientIdPlaceholder()
        {
            string json = "{"
                + "\"id\":\"26.3\",\"type\":\"release\",\"mainClass\":\"MainClass\","
                + "\"arguments\":{\"jvm\":[\"-Djava.library.path=${natives_directory}\",\"--clientId\",\"${clientid}\"],"
                + "\"game\":[\"--username\",\"${auth_player_name}\"]},"
                + "\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("26.3", JNode.Parse(json));
            var service = new LaunchService(_gameDir);

            List<string> args = service.BuildArguments(info, new FakeSession(), new LaunchOptions());

            Assert.DoesNotContain("${clientid}", args);
            Assert.Contains("moonlauncher", args);
        }

        [Fact]
        public void BuildArgumentsIncludesCustomTitleAndExtraArgs()
        {
            string json = "{"
                + "\"id\":\"1.20.1-cmd\",\"type\":\"release\",\"mainClass\":\"MainClass\","
                + "\"minecraftArguments\":\"--username ${auth_player_name}\","
                + "\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("1.20.1-cmd", JNode.Parse(json));
            var service = new LaunchService(_gameDir);

            List<string> args = service.BuildArguments(info, new FakeSession(), new LaunchOptions
            {
                WindowTitle = "My Title",
                ExtraJvmArgs = "-XX:+UseZGC",
                ExtraGameArgs = "--renderDistance 8",
            });

            int titleIndex = args.IndexOf("--title");
            Assert.True(titleIndex > 0);
            Assert.Equal("My Title", args[titleIndex + 1]);
            Assert.Contains("-XX:+UseZGC", args);
            Assert.DoesNotContain("-XX:+UseG1GC", args);
            Assert.Contains("--renderDistance", args);
        }

        [Fact]
        public void BuildArgumentsSubstitutesLegacyAuthSessionAndGameAssets()
        {
            string json = "{"
                + "\"id\":\"1.5.2\",\"type\":\"release\",\"assets\":\"legacy\",\"mainClass\":\"net.minecraft.launchwrapper.Launch\","
                + "\"minecraftArguments\":\"${auth_player_name} ${auth_session} --gameDir ${game_directory} --assetsDir ${game_assets}\","
                + "\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson("1.5.2", JNode.Parse(json));
            var service = new LaunchService(_gameDir);

            List<string> args = service.BuildArguments(info, new FakeSession(), new LaunchOptions());

            Assert.DoesNotContain("${auth_session}", args);
            Assert.DoesNotContain("${game_assets}", args);
            Assert.Contains("token:secret-token:12345678-1234-1234-1234-1234567890ab", args);
            Assert.DoesNotContain("secret-token", args);
            Assert.Contains(Path.Combine(_gameDir, "assets", "virtual", "legacy"), args);
        }

        [Fact]
        public void EmptyLegacyAuthSessionStaysEmpty()
        {
            VersionInfo info = VersionInfo.FromJson("1.5.2", JNode.Parse(
                "{\"id\":\"1.5.2\",\"assets\":\"legacy\",\"mainClass\":\"Main\",\"minecraftArguments\":\"--session ${auth_session}\",\"libraries\":[]}"));
            var service = new LaunchService(_gameDir);

            List<string> args = service.BuildArguments(info, new FakeSession { AccessToken = null }, new LaunchOptions());

            int sessionIndex = args.IndexOf("--session");
            Assert.True(sessionIndex >= 0);
            Assert.Equal(string.Empty, args[sessionIndex + 1]);
        }

        [Theory]
        [InlineData(null, "-XX:+UseG1GC")]
        [InlineData("", "-XX:+UseG1GC")]
        [InlineData("g1gc", "-XX:+UseG1GC")]
        [InlineData("G1GC", "-XX:+UseG1GC")]
        [InlineData("zgc", "-XX:+UseZGC")]
        [InlineData("ZGC", "-XX:+UseZGC")]
        [InlineData("shenandoahgc", "-XX:+UseShenandoahGC")]
        [InlineData("ShenandoahGC", "-XX:+UseShenandoahGC")]
        [InlineData("shenandoah", "-XX:+UseShenandoahGC")]
        [InlineData("unknown-gc", "-XX:+UseG1GC")]
        public void GcSelectionEmitsExactlyOneMatchingFlag(string gc, string expectedFlag)
        {
            VersionInfo info = VersionInfo.FromJson("gc", JNode.Parse(
                "{\"id\":\"gc\",\"mainClass\":\"Main\",\"minecraftArguments\":\"\",\"libraries\":[]}"));
            var service = new LaunchService(_gameDir);

            List<string> args = service.BuildArguments(info, new FakeSession(), new LaunchOptions { Gc = gc });

            Assert.Equal(expectedFlag, args[2]);
            Assert.Single(args, IsPositiveGcFlag);
            ProcessStartInfo startInfo = service.BuildStartInfo(info, new FakeSession(), "java", new LaunchOptions { Gc = gc });
            Assert.Contains(expectedFlag, startInfo.Arguments);
        }

        [Fact]
        public void ExplicitGcInExtraJvmArgsOverridesInstanceSelectionAndDeduplicates()
        {
            VersionInfo info = VersionInfo.FromJson("gc", JNode.Parse(
                "{\"id\":\"gc\",\"mainClass\":\"Main\",\"minecraftArguments\":\"\",\"libraries\":[]}"));
            var service = new LaunchService(_gameDir);

            List<string> other = service.BuildArguments(info, new FakeSession(), new LaunchOptions
            {
                Gc = "shenandoahgc",
                ExtraJvmArgs = "-Dfoo=1 -XX:+UseZGC -XX:+UseZGC",
            });
            Assert.Single(other, IsPositiveGcFlag);
            Assert.Contains("-XX:+UseZGC", other);
            Assert.DoesNotContain("-XX:+UseG1GC", other);
            Assert.DoesNotContain("-XX:+UseShenandoahGC", other);

            List<string> same = service.BuildArguments(info, new FakeSession(), new LaunchOptions
            {
                Gc = "zgc",
                ExtraJvmArgs = "-XX:+UseZGC",
            });
            Assert.Single(same, IsPositiveGcFlag);
            Assert.Contains("-XX:+UseZGC", same);
            Assert.DoesNotContain("-XX:+UseG1GC", same);

            List<string> defaultVsExplicitG1 = service.BuildArguments(info, new FakeSession(), new LaunchOptions
            {
                ExtraJvmArgs = "-XX:+UseG1GC -XX:+UseG1GC",
            });
            Assert.Single(defaultVsExplicitG1, IsPositiveGcFlag);
            Assert.Contains("-XX:+UseG1GC", defaultVsExplicitG1);

            List<string> explicitDisable = service.BuildArguments(info, new FakeSession(), new LaunchOptions
            {
                Gc = "zgc",
                ExtraJvmArgs = "-XX:-UseG1GC",
            });
            Assert.Contains("-XX:-UseG1GC", explicitDisable);
            Assert.DoesNotContain(explicitDisable, IsPositiveGcFlag);
        }

        private static bool IsPositiveGcFlag(string arg)
        {
            return arg.StartsWith("-XX:+Use", StringComparison.Ordinal) && arg.EndsWith("GC", StringComparison.Ordinal);
        }

        private static string Quote(string arg)
        {
            return arg.IndexOfAny(new[] { ' ', '\t', '"' }) >= 0
                ? "\"" + arg.Replace("\"", "\\\"") + "\""
                : arg;
        }
    }
}
