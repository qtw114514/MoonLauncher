using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.Plugins.Packaging;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class MlpPackageTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-mlp-" + Guid.NewGuid().ToString("N"));
        private readonly WidgetPackageStore _store;

        public MlpPackageTests()
        {
            Directory.CreateDirectory(_directory);
            _store = new WidgetPackageStore(Path.Combine(_directory, "widgets"), new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "settings.json")));
        }

        [Fact]
        public void L0PackagePacksVerifiesAndInstallsWithoutSignature()
        {
            string source = Path.Combine(_directory, "l0");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "manifest.json"), "{\"schema\":1,\"id\":\"card\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",\"slot\":\"home.right\"}]}");
            File.WriteAllText(Path.Combine(source, "card.json"), "{\"text\":\"hello\"}");
            string mlp = Path.Combine(_directory, "card.mlp");

            MlpPackageBuilder.Pack(source, mlp);
            MlpPackage verified = _store.Verify(mlp);
            Assert.Equal("card", verified.Id);
            Assert.False(verified.IsSigned);
            _store.Install(mlp, null);
            Assert.Single(Directory.GetFiles(Path.Combine(_directory, "widgets", "Packages", "card", "1.0.0"), "manifest.json"));
        }

        [Fact]
        public void L0PackageRejectsAssembliesScriptsAndTraversalEntries()
        {
            string traversal = WriteRawZip("traversal.mlp", new Dictionary<string, string> { ["../evil.json"] = "{}" });
            Assert.Equal("traversal", Assert.Throws<WidgetPackageException>(() => MlpPackage.Read(traversal)).Code);

            string rooted = WriteRawZip("rooted.mlp", new Dictionary<string, string> { ["/evil.json"] = "{}" });
            Assert.Equal("traversal", Assert.Throws<WidgetPackageException>(() => MlpPackage.Read(rooted)).Code);

            string l0Dir = Path.Combine(_directory, "l0-exe");
            Directory.CreateDirectory(l0Dir);
            File.WriteAllText(Path.Combine(l0Dir, "manifest.json"), "{\"schema\":1,\"id\":\"card\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",\"slot\":\"home.right\"}]}");
            File.WriteAllBytes(Path.Combine(l0Dir, "payload.bin"), new byte[] { 0x4D, 0x5A, 0x90 });
            Assert.Equal("l0-code", Assert.Throws<WidgetPackageException>(() => MlpPackageBuilder.Pack(l0Dir, Path.Combine(_directory, "exe.mlp"))).Code);
        }

        [Fact]
        public void ZipBombCompressionRatioIsRejected()
        {
            string bomb = Path.Combine(_directory, "bomb.mlp");
            using (var stream = new FileStream(bomb, FileMode.Create))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                ZipArchiveEntry entry = archive.CreateEntry("manifest.json");
                using (Stream output = entry.Open())
                {
                    byte[] zeros = new byte[256 * 1024];
                    output.Write(zeros, 0, zeros.Length);
                }
            }

            Assert.Equal("bomb", Assert.Throws<WidgetPackageException>(() => MlpPackage.Read(bomb)).Code);
        }

        [Fact]
        public void UnsignedL1IsRejectedAndTamperingBreaksTrustedSignature()
        {
            string source = Path.Combine(_directory, "l1");
            Directory.CreateDirectory(source);
            byte[] dll = File.ReadAllBytes(typeof(SampleWidgetPlugin.SampleWidgetPlugin).Assembly.Location);
            File.WriteAllBytes(Path.Combine(source, "SampleWidgetPlugin.dll"), dll);
            File.WriteAllText(Path.Combine(source, "manifest.json"), "{\"schema\":1,\"id\":\"counter\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"SampleWidgetPlugin.dll\",\"sha256\":\"" + new string('0', 64) + "\",\"widgets\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\"}]}");

            string unsignedMlp = Path.Combine(_directory, "unsigned.mlp");
            MlpPackageBuilder.Pack(source, unsignedMlp);
            Assert.Equal("signature", Assert.Throws<WidgetPackageException>(() => _store.Verify(unsignedMlp)).Code);

            using (RSA rsa = RSA.Create(2048))
            {
                _store.AddTrustedKey("dev", rsa);
                string signedMlp = Path.Combine(_directory, "signed.mlp");
                MlpPackageBuilder.Pack(source, signedMlp, rsa, "dev");
                MlpPackage verified = _store.Verify(signedMlp);
                Assert.True(verified.SignatureVerified);
                Assert.Equal("dev", verified.SignatureKeyId);

                byte[] tampered = File.ReadAllBytes(signedMlp);
                string tamperedPath = Path.Combine(_directory, "tampered.mlp");
                File.WriteAllBytes(tamperedPath, FlipEntryByte(tampered, "manifest.json"));
                Assert.Equal("hash", Assert.Throws<WidgetPackageException>(() => _store.Verify(tamperedPath)).Code);
            }
        }

        [Fact]
        public async Task L1TemplatePackageInstallsAndRunsCounterThroughSandboxedHost()
        {
            string repoRoot = FindRoot();
            string packageDir = Path.Combine(repoRoot, "plugins", "l1-widget-template", "package");
            string mlp = Path.Combine(_directory, "counter.mlp");
            using (RSA rsa = RSA.Create(2048))
            {
                _store.AddTrustedKey("template-test", rsa);
                MlpPackageBuilder.Pack(packageDir, mlp, rsa, "template-test");
                var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "settings.json"));
                var manager = new WidgetManager(Path.Combine(_directory, "widgets", "Installed"), settings);
                await manager.InstallAsync(mlp, CancellationToken.None);

                string first = await manager.InvokeL1Async("sample-l1-counter", "sample-widget", "increment", "null", CancellationToken.None);
                string second = await manager.InvokeL1Async("sample-l1-counter", "sample-widget", "increment", "null", CancellationToken.None);
                Assert.Contains("\"count\":1", first);
                Assert.Contains("\"count\":2", second);
            }
        }

        [Fact]
        public async Task L1InvokeRoundTripsArgumentsContainingQuotesBackslashesAndNewlines()
        {
            string repoRoot = FindRoot();
            string packageDir = Path.Combine(repoRoot, "plugins", "l1-widget-template", "package");
            string mlp = Path.Combine(_directory, "echo.mlp");
            using (RSA rsa = RSA.Create(2048))
            {
                _store.AddTrustedKey("template-echo", rsa);
                MlpPackageBuilder.Pack(packageDir, mlp, rsa, "template-echo");
                var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "echo-settings.json"));
                var manager = new WidgetManager(Path.Combine(_directory, "widgets", "Installed"), settings);
                await manager.InstallAsync(mlp, CancellationToken.None);

                string tricky = "{\"q\":\"he said \\\"hi\\\"\",\"p\":\"C:\\\\Program Files\\\\x\",\"n\":\"a\\nb\\tc\\rd\",\"c\":\"\\u0001\",\"inj\":\"\\\"},{\\\"widgetId\\\":\\\"evil\\\"\"}";
                string echoed = await manager.InvokeL1Async("sample-l1-counter", "sample-widget", "echo", tricky, CancellationToken.None);
                Assert.Equal(tricky, echoed);
            }
        }

        [Fact]
        public async Task L1SandboxBlocksChildProcessFileEscapeAndRawNetwork()
        {
            string repoRoot = FindRoot();
#if RELEASE
            const string configuration = "Release";
#else
            const string configuration = "Debug";
#endif
            string hostPath = Path.Combine(repoRoot, "src", "MoonLauncher.PluginHost", "bin", configuration, "net8.0", "MoonLauncher.PluginHost.dll");
            string dir = Path.Combine(_directory, "spawn-test");
            Directory.CreateDirectory(dir);
            string canary = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ml-sandbox-canary-" + Guid.NewGuid().ToString("N") + ".txt");
            Environment.SetEnvironmentVariable("ML_SANDBOX_CANARY", canary);
            string source = @"using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
public sealed class P : IPlugin
{
    private IPluginContext ctx;
    public Task InitializeAsync(IPluginContext c) { ctx = c; return Task.CompletedTask; }
    public Task<string> InvokeAsync(string m, string a)
    {
        string spawn = Try(() => { Process.Start(""cmd.exe"", ""/c echo hi""); return ""spawned""; });
        string write = Try(() => { File.WriteAllText(Environment.GetEnvironmentVariable(""ML_SANDBOX_CANARY""), ""x""); return ""wrote""; });
        string net = Try(() => { var c = new TcpClient(); c.Connect(""1.1.1.1"", 443); c.Close(); return ""connected""; });
        string priv = Try(() => { string p = Path.Combine(ctx.PluginDirectory, ""ok.txt""); File.WriteAllText(p, ""ok""); return File.Exists(p) ? ""private-ok"" : ""missing""; });
        string proxy = Try(() => ctx.InvokeHostAsync(""host.http"", ""{\""url\"":\""https://evil.example.com/\""}"").GetAwaiter().GetResult());
        return Task.FromResult((char)34 + string.Join(""|"", spawn, write, net, priv, proxy) + (char)34);
    }
    private static string Try(Func<string> action) { try { return action(); } catch (Exception e) { return e.GetType().Name; } }
    public Task ShutdownAsync() { return Task.CompletedTask; }
}";
            File.WriteAllText(Path.Combine(dir, "p.cs"), source);
            File.WriteAllText(Path.Combine(dir, "p.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework><LangVersion>7.3</LangVersion><Nullable>disable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include=\"" + Path.Combine(repoRoot, "src", "MoonLauncher.Abstractions", "MoonLauncher.Abstractions.csproj") + "\" /></ItemGroup></Project>");
            int exit = await RunDotnet($"build \"{Path.Combine(dir, "p.csproj")}\" --nologo --verbosity quiet");
            Assert.Equal(0, exit);
            string dll = Path.Combine(dir, "bin", "Debug", "netstandard2.0", "p.dll");
            string hash = MlpPackage.Sha256Hex(File.ReadAllBytes(dll));
            var manifest = L1ManifestParser.Parse("{\"schema\":1,\"id\":\"spawn\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"p.dll\",\"sha256\":\"" + hash + "\"}");
            var trust = new L1TrustPolicy();
            trust.ConfirmUnsignedRisk(manifest);
            trust.Authorize(manifest, dll, true);
            try
            {
                using (var process = new L1PluginProcess(manifest, dll, new PluginHostOptions(hostPath)))
                {
                    await process.StartAsync(CancellationToken.None);
                    string result = await process.InvokeAsync("try", "null", CancellationToken.None);
                    string[] parts = result.Trim('"').Split('|');
                    Assert.Equal(5, parts.Length);
                    Assert.NotEqual("spawned", parts[0]);
                    Assert.Equal("UnauthorizedAccessException", parts[1]);
                    Assert.Equal("SocketException", parts[2]);
                    Assert.Equal("private-ok", parts[3]);
                    Assert.Equal("RpcException", parts[4]);

                    Assert.False(File.Exists(canary));
                }
            }
            finally
            {
                if (File.Exists(canary)) File.Delete(canary);
            }
        }

        private string WriteRawZip(string fileName, Dictionary<string, string> entries)
        {
            string path = Path.Combine(_directory, fileName);
            using (var stream = new FileStream(path, FileMode.Create))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var pair in entries)
                {
                    ZipArchiveEntry entry = archive.CreateEntry(pair.Key);
                    using (var writer = new StreamWriter(entry.Open()))
                    {
                        writer.Write(pair.Value);
                    }
                }
            }

            return path;
        }

        private static byte[] FlipEntryByte(byte[] zip, string entryName)
        {
            using (var stream = new MemoryStream())
            {
                stream.Write(zip, 0, zip.Length);
                stream.Position = 0;
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, true))
                {
                    ZipArchiveEntry entry = archive.GetEntry(entryName);
                    using (Stream content = entry.Open())
                    {
                        int value = content.ReadByte();
                        content.Position = 0;
                        content.WriteByte((byte)(value ^ 0x01));
                    }
                }

                return stream.ToArray();
            }
        }

        private static async Task<int> RunDotnet(string arguments)
        {
            var start = new System.Diagnostics.ProcessStartInfo("dotnet", arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.Environment["RestoreSources"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            start.Environment["RestoreIgnoreFailedSources"] = "true";
            using (var process = System.Diagnostics.Process.Start(start))
            {
                string output = await process.StandardOutput.ReadToEndAsync() + await process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                Assert.True(process.ExitCode == 0, output);
                return process.ExitCode;
            }
        }

        private static string FindRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "MoonLauncher.sln")))
            {
                directory = directory.Parent;
            }

            return directory.FullName;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_directory, true);
            }
            catch
            {
            }
        }
    }
}
