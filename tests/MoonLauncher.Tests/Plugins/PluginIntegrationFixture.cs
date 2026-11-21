using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class PluginIntegrationFixture : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-plugin-fixture-" + Guid.NewGuid().ToString("N"));

        public PluginIntegrationFixture()
        {
            Directory.CreateDirectory(_directory);
            Root = FindRoot();
            #if RELEASE
            const string configuration = "Release";
#else
            const string configuration = "Debug";
#endif
            HostPath = Path.Combine(Root, "src", "MoonLauncher.PluginHost", "bin", configuration, "net8.0", "MoonLauncher.PluginHost.dll");
            Assert.True(File.Exists(HostPath), "Build MoonLauncher.PluginHost before running plugin integration tests: " + HostPath);
            AssemblyPath = CompilePlugin();
        }

        public string Root { get; private set; }

        public string HostPath { get; private set; }

        public string AssemblyPath { get; private set; }

        public L1PluginManifest Manifest(string signature = null)
        {
            string hash;
            using (var sha = SHA256.Create())
            {
                hash = string.Concat(Array.ConvertAll(sha.ComputeHash(File.ReadAllBytes(AssemblyPath)), value => value.ToString("x2")));
            }

            string signatureJson = signature == null ? string.Empty :
                ",\"signature\":{\"algorithm\":\"rsa-sha256\",\"keyId\":\"release.plugins\",\"value\":\"" + signature + "\"}";
            return L1ManifestParser.Parse("{\"schema\":1,\"id\":\"fixture\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"FixturePlugin.dll\",\"sha256\":\"" + hash + "\"" + signatureJson + "}");
        }

        internal L1PluginProcess CreateProcess(L1TrustPolicy trust, PluginHostOptions options = null)
        {
            L1PluginManifest manifest = Manifest();
            trust.ConfirmUnsignedRisk(manifest);
            trust.Authorize(manifest, AssemblyPath, true);
            return new L1PluginProcess(manifest, AssemblyPath, options ?? new PluginHostOptions(HostPath));
        }

        public PluginManager CreateManager(L1TrustPolicy trust, out PluginHostOptions options)
        {
            options = new PluginHostOptions(HostPath);
            return new PluginManager(options, trust);
        }

        public string WriteManifest(L1PluginManifest manifest)
        {
            string path = Path.Combine(_directory, "plugin.json");
            string json = "{\"schema\":1,\"id\":\"fixture\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"FixturePlugin.dll\",\"sha256\":\"" + manifest.Sha256 + "\"}";
            File.WriteAllText(path, json);
            return path;
        }

        private string CompilePlugin()
        {
            string source = """
using System;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
public sealed class FixturePlugin : IPlugin
{
    private IPluginContext context;
    public Task InitializeAsync(IPluginContext value)
    {
        context = value;
        Console.WriteLine("plugin stdout noise");
        return Task.CompletedTask;
    }
    public async Task<string> InvokeAsync(string method, string argumentsJson)
    {
        Console.WriteLine("invoke stdout noise");
        if (method == "echo") return argumentsJson;
        if (method == "answer") return "{\"value\":42}";
        if (method == "context") return "{\"id\":\"" + context.PluginId + "\"}";
        if (method == "large") return ((char)34) + new string('x', 200000) + (char)34;
        if (method == "delay") { await Task.Delay(10000); return "null"; }
        if (method == "crash") Environment.Exit(23);
        throw new InvalidOperationException("unknown method");
    }
    public Task ShutdownAsync() { return Task.CompletedTask; }
}
""";
            string project = Path.Combine(_directory, "fixture.csproj");
            File.WriteAllText(Path.Combine(_directory, "FixturePlugin.cs"), source);
            string abstraction = Path.Combine(Root, "src", "MoonLauncher.Abstractions", "MoonLauncher.Abstractions.csproj");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework><LangVersion>7.3</LangVersion><Nullable>disable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include=\"" + abstraction + "\" /></ItemGroup></Project>");
            var start = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = "build \"" + project + "\" --nologo --verbosity quiet"
                    + " -p:RestoreSources=" + Quote(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages"))
                    + " -p:RestoreIgnoreFailedSources=true",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (Process process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.True(process.ExitCode == 0, output);
            }

            string built = Path.Combine(_directory, "bin", "Debug", "netstandard2.0", "fixture.dll");
            string destination = Path.Combine(_directory, "FixturePlugin.dll");
            File.Copy(built, destination, true);
            return destination;
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string FindRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "MoonLauncher.sln")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("repository root was not found");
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
