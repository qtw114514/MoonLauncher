using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class L1HostHttpReverseE2ETests
    {
        [Fact]
        public async Task HostHttpAsyncAwaitWithMainHandlerReturnsBridgedResponse()
        {
            string output = await RunBridgeProbeAsync((method, args, ct) => Task.FromResult("{\"code\":200}"), syncWait: false);
            Assert.Contains("bridge:True", output);
        }

        [Fact]
        public async Task HostHttpSyncGetResultWithMainHandlerDoesNotDeadlock()
        {
            string output = await RunBridgeProbeAsync((method, args, ct) => Task.FromResult("{\"code\":200}"), syncWait: true);
            Assert.Contains("bridge:True", output);
        }

        [Fact]
        public async Task HostHttpWithoutMainHandlerReturnsRpcException()
        {
            string output = await RunBridgeProbeAsync(null, syncWait: false);
            Assert.Contains("caught:Rpx:Rpx", output);
        }

        [Fact]
        public async Task HostHttpWhenMainHandlerRejectsReturnsRpcException()
        {
            string output = await RunBridgeProbeAsync((method, args, ct) => throw new InvalidOperationException("domain not allowed"), syncWait: false);
            Assert.Contains("caught:Rpx:Rpx", output);
        }

        private static async Task<string> RunBridgeProbeAsync(Func<string, string, CancellationToken, Task<string>> handler, bool syncWait)
        {
            string repoRoot = FindRepoRoot();
#if RELEASE
            const string configuration = "Release";
#else
            const string configuration = "Debug";
#endif
            string hostPath = Path.Combine(repoRoot, "src", "MoonLauncher.PluginHost", "bin", configuration, "net8.0", "MoonLauncher.PluginHost.dll");
            string dir = Path.Combine(Path.GetTempPath(), "ml-l1-bridge-e2e-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string callExpr = syncWait
                    ? "ctx.InvokeHostAsync(\"host.http\", \"{\\\"url\\\":\\\"https://example.com/\\\"}\").GetAwaiter().GetResult()"
                    : "await ctx.InvokeHostAsync(\"host.http\", \"{\\\"url\\\":\\\"https://example.com/\\\"}\")";
                string methodDecl = syncWait
                    ? "public Task<string> InvokeAsync(string m, string a) { try { string r = " + callExpr + "; return Task.FromResult(\"\\\"bridge:\" + r.Contains(\"200\") + \"\\\"\"); } catch (Exception e) { return Task.FromResult(\"\\\"caught:Rpx:\" + (e is System.Reflection.TargetInvocationException ? \"t\" : \"Rpx\") + \"\\\"\"); } }"
                    : "public async Task<string> InvokeAsync(string m, string a) { try { string r = " + callExpr + "; return \"\\\"bridge:\" + r.Contains(\"200\") + \"\\\"\"; } catch (Exception e) { return \"\\\"caught:Rpx:\" + (e.GetType().Name == \"RpcException\" ? \"Rpx\" : e.GetType().Name) + \"\\\"\"; } }";
                string source = "using System; using System.Threading.Tasks; using MoonLauncher.Abstractions.Plugins;"
                    + "public sealed class P : IPlugin { private IPluginContext ctx;"
                    + "public Task InitializeAsync(IPluginContext c) { ctx = c; return Task.CompletedTask; }"
                    + methodDecl
                    + "public Task ShutdownAsync() { return Task.CompletedTask; } }";
                string srcDir = Path.Combine(dir, "src");
                Directory.CreateDirectory(srcDir);
                File.WriteAllText(Path.Combine(srcDir, "p.cs"), source);
                File.WriteAllText(Path.Combine(srcDir, "p.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework><LangVersion>7.3</LangVersion><Nullable>disable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include=\"" + Path.Combine(repoRoot, "src", "MoonLauncher.Abstractions", "MoonLauncher.Abstractions.csproj") + "\" /></ItemGroup></Project>");
                Assert.Equal(0, await BuildAsync(Path.Combine(srcDir, "p.csproj")));
                string dll = Path.Combine(srcDir, "bin", "Debug", "netstandard2.0", "p.dll");
                string hash;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(dll))).Replace("-", "").ToLowerInvariant();
                }
                var manifest = L1ManifestParser.Parse("{\"schema\":1,\"id\":\"bridge-e2e\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"p.dll\",\"sha256\":\"" + hash + "\"}");
                var trust = new L1TrustPolicy();
                trust.ConfirmUnsignedRisk(manifest);
                trust.Authorize(manifest, dll, true);

                using (var process = new L1PluginProcess(manifest, dll, new PluginHostOptions(hostPath), handler))
                {
                    await process.StartAsync(CancellationToken.None);
                    return await process.InvokeAsync("probe", "null", CancellationToken.None);
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static async Task<int> BuildAsync(string project)
        {
            var psi = new ProcessStartInfo("dotnet", "build \"" + project + "\" --nologo --verbosity quiet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var p = Process.Start(psi))
            {
                Task<string> stdout = p.StandardOutput.ReadToEndAsync();
                Task<string> stderr = p.StandardError.ReadToEndAsync();
                await Task.WhenAll(p.WaitForExitAsync(), stdout, stderr);
                return p.ExitCode;
            }
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MoonLauncher.sln"))) dir = dir.Parent;
            return dir.FullName;
        }
    }
}
