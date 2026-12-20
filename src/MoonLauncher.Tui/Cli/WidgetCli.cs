using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Settings;
using MoonLauncher.Core.Updates;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.Plugins.Packaging;

namespace MoonLauncher.Tui.Cli
{
    public static class WidgetCli
    {
        public static bool TryRun(string[] args, out int exitCode)
        {
            exitCode = 0;
            if (args == null || args.Length == 0
                || (!string.Equals(args[0], "--widget", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(args[0], "widget", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            ConsoleAttachment.EnsureAttached();
            try
            {
                exitCode = Execute(args.Skip(1).ToArray());
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine(ex.Message);
                exitCode = 2;
            }
            catch (Exception ex) when (ex is WidgetPackageException || ex is PluginManifestException
                || ex is PluginTrustException || ex is PluginException || ex is IOException
                || ex is UnauthorizedAccessException || ex is KeyNotFoundException || ex is InvalidOperationException)
            {
                Log.Warn("widget CLI failed: " + ex);
                Console.Error.WriteLine(ex.Message);
                exitCode = 1;
            }

            return true;
        }

        private static int Execute(string[] args)
        {
            if (args.Length == 0 || args[0] == "help" || args[0] == "--help" || args[0] == "-h")
            {
                PrintUsage();
                return args.Length == 0 ? 2 : 0;
            }

            string command = args[0].ToLowerInvariant();
            var options = ParseOptions(command, args.Skip(1).ToArray());
            string configRoot = options.TryGetValue("data-dir", out string customDir)
                ? Path.GetFullPath(customDir)
                : Path.Combine(AppPaths.ConfigDir, "Widgets");
            Directory.CreateDirectory(configRoot);
            var settings = options.ContainsKey("data-dir")
                ? new Settings(Path.Combine(configRoot, "settings.json"))
                : new Settings();
            var store = new WidgetPackageStore(configRoot, settings);
            var manager = new WidgetManager(Path.Combine(configRoot, "Installed"), settings);

            switch (command)
            {
                case "pack":
                {
                    string source = Required(options, "source");
                    string output = Required(options, "output");
                    RSA key = null;
                    string keyId = options.GetValueOrDefault("key-id");
                    if (options.TryGetValue("key", out string keyPath))
                    {
                        key = LoadRsa(keyPath);
                        if (string.IsNullOrEmpty(keyId))
                        {
                            throw new ArgumentException("--key-id is required when --key is used");
                        }
                    }

                    MlpPackage packed = MlpPackageBuilder.Pack(source, output, key, keyId);
                    Console.WriteLine($"{packed.Id} {packed.Version} ({packed.Kind}) -> {Path.GetFullPath(output)}");
                    return 0;
                }
                case "verify":
                {
                    string path = Required(options, "path");
                    if (IsPlainTextFile(path))
                    {
                        L0PluginManifest declarative = L0ManifestParser.ParseDeclarative(File.ReadAllText(path, Encoding.UTF8));
                        Console.WriteLine($"{declarative.Id} {declarative.Version} ({declarative.Kind}) declarative schema OK");
                        return 0;
                    }

                    MlpPackage package = store.Verify(path);
                    bool l1 = package.Kind == "l1";
                    if (l1 && !package.SignatureVerified)
                    {
                        throw new WidgetPackageException("signature", L.Widgets.ErrorUnsignedL1);
                    }

                    Console.WriteLine($"{package.Id} {package.Version} ({package.Kind}) sha256/signature OK");
                    return 0;
                }
                case "install":
                {
                    string path = Required(options, "path");
                    var grants = new List<string>();
                    if (options.TryGetValue("grant-domain", out string domain))
                    {
                        grants.AddRange(domain.Split(',', StringSplitOptions.RemoveEmptyEntries));
                    }

                    if (options.ContainsKey("grant-all"))
                    {
                        if (IsPlainTextFile(path))
                        {
                            L0PluginManifest declarative = L0ManifestParser.ParseDeclarative(File.ReadAllText(path, Encoding.UTF8));
                            grants.AddRange(declarative.Permissions.Select(p => p.Domain));
                            if (declarative.Kind == "l1" && declarative.Primitives.OfType<L0WidgetPrimitive>()
                                .Any(widget => widget.Contribution != null && !widget.Contribution.Slot.StartsWith("home.", StringComparison.Ordinal)))
                            {
                                grants.Add("ui-scope:l1");
                            }
                        }
                        else
                        {
                            MlpPackage inspected = MlpPackage.Read(path);
                            var declared = inspected.Kind == "l0" ? inspected.L0.Permissions : inspected.L1.Permissions;
                            grants.AddRange(declared.Select(p => p.Domain));
                        }
                    }

                    WidgetInstallResult result = manager.InstallAsync(path, grants, CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine(string.Format(L.Widgets.InstallSuccessFormat, result.PluginId));
                    return 0;
                }
                case "list":
                {
                    IList<Abstractions.Plugins.InstalledWidget> widgets = manager.GetWidgetsAsync(CancellationToken.None).GetAwaiter().GetResult();
                    foreach (var widget in widgets)
                    {
                        string perms = widget.Permissions.Count == 0 ? "none" : string.Join(",", widget.Permissions);
                        Console.WriteLine($"{widget.PluginId}/{widget.WidgetId} [{widget.Kind}] {widget.Version} enabled={widget.IsEnabled} permissions={perms} {widget.Title}");
                    }

                    return 0;
                }
                case "run":
                {
                    string pluginId = Required(options, "plugin-id");
                    return RunPlugin(pluginId, options, manager);
                }
                case "keygen":
                {
                    string output = Required(options, "output");
                    using RSA rsa = RSA.Create(3072);
                    string publicPath = options.TryGetValue("public-output", out string pub) ? pub : Path.ChangeExtension(output, ".public.xml");
                    string parent = Path.GetDirectoryName(Path.GetFullPath(output));
                    if (!string.IsNullOrEmpty(parent)) { Directory.CreateDirectory(parent); }
                    if (!string.IsNullOrEmpty(Path.GetDirectoryName(Path.GetFullPath(publicPath)))) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(publicPath))); }
                    WritePrivateKeyAtomic(output, rsa.ToXmlString(true));
                    File.WriteAllText(publicPath, rsa.ToXmlString(false));
                    Console.WriteLine($"private={Path.GetFullPath(output)} public={Path.GetFullPath(publicPath)}");
                    return 0;
                }
                case "export-contract":
                {
                    string destination = Required(options, "output");
                    Directory.CreateDirectory(destination);
                    string target = Path.Combine(destination, "MoonLauncher.Abstractions.dll");
                    using (Stream source = typeof(WidgetCli).Assembly.GetManifestResourceStream("MoonLauncher.Abstractions.dll"))
                    {
                        if (source == null)
                        {
                            throw new FileNotFoundException("MoonLauncher.Abstractions.dll is not embedded in the launcher");
                        }

                        using (var output = File.Create(target))
                        {
                            source.CopyTo(output);
                        }
                    }
                    Console.WriteLine(target);
                    return 0;
                }
                case "trust":
                {
                    string keyPath = Required(options, "key");
                    string keyId = options.TryGetValue("key-id", out string id) ? id : Path.GetFileNameWithoutExtension(keyPath);
                    using RSA rsa = LoadRsa(keyPath);
                    store.AddTrustedKey(keyId, rsa);
                    Console.WriteLine($"trusted key '{keyId}' ({FeedSignature.Fingerprint(rsa.ToXmlString(false))})");
                    return 0;
                }
                case "uninstall":
                {
                    manager.UninstallAsync(Required(options, "plugin-id"), CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine(L.Widgets.Uninstall);
                    return 0;
                }
                default:
                    Console.Error.WriteLine($"unknown widget command: {command}");
                    PrintUsage();
                    return 2;
            }
        }

        private static void WritePrivateKeyAtomic(string output, string xml)
        {
            string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    File.WriteAllText(temp, xml);
                }
                else
                {
                    // Create with 0600 up front so the key is never briefly group/world-readable.
                    using var stream = new FileStream(temp, new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.Write,
                        Share = FileShare.None,
                        BufferSize = 4096,
                        UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    });
                    byte[] bytes = new UTF8Encoding(false).GetBytes(xml);
                    stream.Write(bytes, 0, bytes.Length);
                }

                File.Move(temp, output, true);
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
        }

        private static int RunPlugin(string pluginId, Dictionary<string, string> options, WidgetManager manager)
        {
            if (options.TryGetValue("host", out string customHost))
            {
                Environment.SetEnvironmentVariable("MOONLAUNCHER_PLUGIN_HOST", Path.GetFullPath(customHost));
            }

            MlpPackage active = manager.Packages.GetActive(pluginId);
            if (active == null || active.Kind != "l1")
            {
                throw new KeyNotFoundException("installed L1 package was not found: " + pluginId);
            }

            string widgetId = options.TryGetValue("widget", out string id)
                ? id
                : active.L1.Widgets[0].Id;
            string rpc = options.TryGetValue("rpc", out string method) ? method : "get";
            string arguments = options.TryGetValue("args", out string json) ? json : "null";
            string result = manager.InvokeL1Async(pluginId, widgetId, rpc, arguments, CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine(result);
            return 0;
        }

        private static RSA LoadRsa(string path)
        {
            string text = File.ReadAllText(path).Trim();
            var rsa = RSA.Create();
            if (text.Contains("BEGIN", StringComparison.Ordinal))
            {
                rsa.ImportFromPem(text);
            }
            else
            {
                rsa.FromXmlString(text);
            }

            return rsa;
        }

        private static Dictionary<string, string> ParseOptions(string command, string[] args)
        {
            string positionalKey = command == "pack" ? "source"
                : command == "verify" || command == "install" ? "path"
                : command == "run" || command == "uninstall" ? "plugin-id" : null;
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    string key = args[i].Substring(2);
                    map[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)
                        ? args[++i]
                        : "true";
                }
                else if (positionalKey != null && !map.ContainsKey(positionalKey))
                {
                    map[positionalKey] = args[i];
                }
            }

            return map;
        }

        private static string Required(Dictionary<string, string> options, string key)
        {
            if (!options.TryGetValue(key, out string value) || string.IsNullOrWhiteSpace(value) || value == "true")
            {
                throw new ArgumentException($"missing required option --{key}");
            }

            return value;
        }

        private static bool IsPlainTextFile(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                var buffer = new byte[4096];
                int read = stream.Read(buffer, 0, buffer.Length);
                int index = read >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF ? 3 : 0;
                while (index < read)
                {
                    byte b = buffer[index];
                    if (b == ' ' || b == '\t' || b == '\r' || b == '\n')
                    {
                        index++;
                        continue;
                    }

                    return b == (byte)'{';
                }

                return false;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("MoonLauncher widget toolchain:");
            Console.WriteLine("  --widget pack <dir> --output <file.mlp> [--key <xml|pem> --key-id <id>]");
            Console.WriteLine("  --widget verify <file.mlp>");
            Console.WriteLine("  --widget install <file.mlp> [--grant-domain <domain>] [--grant-all]");
            Console.WriteLine("  --widget list");
            Console.WriteLine("  --widget run <plugin-id> [--widget <widget-id> --rpc <method> --args <json>] [--host <dll>]");
            Console.WriteLine("  --widget keygen --output <private.xml> [--public-output <public.xml>]");
            Console.WriteLine("  --widget export-contract --output <dir>");
            Console.WriteLine("  --widget trust --key <public.xml|pem> [--key-id <id>]");
            Console.WriteLine("  --widget uninstall <plugin-id>");
        }
    }
}
