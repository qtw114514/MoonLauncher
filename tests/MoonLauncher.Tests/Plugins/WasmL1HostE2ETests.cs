using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WasmL1HostE2ETests : IDisposable
    {
        private readonly string _tempDir;

        public WasmL1HostE2ETests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ml-wasm-e2e-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                try
                {
                    Directory.Delete(_tempDir, true);
                }
                catch
                {
                }
            }
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MoonLauncher.sln")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }

            throw new DirectoryNotFoundException("MoonLauncher.sln not found");
        }

        private static string FindTuiHostDll(string root)
        {
            foreach (string config in new[] { "Debug", "Release" })
            {
                string candidate = Path.Combine(root, "src", "MoonLauncher.Tui", "bin", config, "net8.0", "MoonLauncher.Tui.dll");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new FileNotFoundException("MoonLauncher.Tui.dll not found");
        }

        private static string ComputeSha256Hex(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                var chars = new char[hash.Length * 2];
                const string Hex = "0123456789abcdef";
                for (int i = 0; i < hash.Length; i++)
                {
                    chars[i * 2] = Hex[hash[i] >> 4];
                    chars[i * 2 + 1] = Hex[hash[i] & 0xF];
                }

                return new string(chars);
            }
        }

        private static string ResolveDotnetPath()
        {
            const string macDefault = "/usr/local/share/dotnet/dotnet";
            return File.Exists(macDefault) ? macDefault : "dotnet";
        }

        [Fact]
        public async Task SelfHostSubprocess_LoadsWasmWidgetAndHandlesReverseRpc()
        {
            string root = FindRepoRoot();
            string wasmPath = Path.Combine(root, "plugins", "l1-widget-template", "package", "SampleWidget.wasm");
            string tuiDll = FindTuiHostDll(root);
            string sha256 = ComputeSha256Hex(wasmPath);

            string manifestJson = "{"
                + "\"schema\":1,"
                + "\"id\":\"demo-wasm-glass\","
                + "\"version\":\"1.0.0\","
                + "\"kind\":\"l1\","
                + "\"entry\":\"SampleWidget.wasm\","
                + "\"sha256\":\"" + sha256 + "\","
                + "\"widgets\":[{\"type\":\"widget\",\"id\":\"glass-control\",\"title\":\"Liquid Glass\"}]"
                + "}";
            L1PluginManifest manifest = L1ManifestParser.Parse(manifestJson);

            bool commandInvoked = false;
            var commands = new L0CommandDispatcher();
            commands.Register("theme.toggle", () =>
            {
                commandInvoked = true;
                return Task.CompletedTask;
            });
            var uiBridge = new LauncherWidgetHostBridge(
                commands,
                () => LauncherWidgetHostBridge.BuildLauncherStateJson(
                    "tui", "dark", "#FF3B6CE3", "en-US", "home", "1.21.4", 2, "Alex", "Offline", false));

            var options = new PluginHostOptions(tuiDll)
            {
                UseSelfHost = true,
                DotnetPath = ResolveDotnetPath(),
            };

            using (var hostBridge = new MainProcessHostBridge(manifest.Id, _tempDir, uiBridge))
            using (var process = new L1PluginProcess(manifest, wasmPath, options, hostBridge.HandleAsync))
            {
                await process.StartAsync(CancellationToken.None);

                string listRaw = await process.InvokeAsync("widget.list", "{}", CancellationToken.None);
                Assert.Contains("glass-control", listRaw);

                string renderRaw = await process.InvokeAsync("widget.render", "{\"widgetId\":\"glass-control\"}", CancellationToken.None);
                JNode renderNode = JNode.Parse(renderRaw);
                Assert.NotNull(renderNode["layout"]);
                Assert.Contains("specularRim", renderRaw);
                Assert.Single(hostBridge.SnapshotAssets());
                Assert.Equal("lens", hostBridge.SnapshotAssets()[0].Id);

                string eventRaw = await process.InvokeAsync("widget.event", "{\"widgetId\":\"glass-control\",\"eventId\":\"toggle-theme\"}", CancellationToken.None);
                Assert.Contains("Theme toggled via WASM", eventRaw);
                Assert.True(commandInvoked);

                process.Stop();
            }
        }
    }
}
