using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public enum EasyTierNatType
    {
        Unknown,
        OpenInternet,
        NoPat,
        FullCone,
        Restricted,
        PortRestricted,
        Symmetric,
        SymmetricUdpWall,
        SymmetricEasyIncrease,
        SymmetricEasyDecrease,
    }

    public sealed class EasyTierPeer
    {
        public string Hostname { get; set; }

        public IPAddress Ipv4 { get; set; }

        public bool IsLocal { get; set; }

        public EasyTierNatType NatType { get; set; }
    }

    public sealed class EasyTierPortForward
    {
        public string Protocol { get; set; }

        public string LocalEndpoint { get; set; }

        public string RemoteEndpoint { get; set; }
    }

    public sealed class EasyTierHostConfig
    {
        public ScaffoldingRoomCode RoomCode { get; set; }

        public int ScaffoldingPort { get; set; }

        public int MinecraftPort { get; set; }

        public IList<string> PublicNodes { get; set; }
    }

    public sealed class EasyTierGuestConfig
    {
        public ScaffoldingRoomCode RoomCode { get; set; }

        public IList<string> PublicNodes { get; set; }
    }

    public interface IEasyTierInstance : IDisposable
    {
        bool IsAlive { get; }

        Task<IList<EasyTierPeer>> GetPeersAsync(CancellationToken cancellationToken);

        Task<bool> AddPortForwardsAsync(IList<EasyTierPortForward> forwards, CancellationToken cancellationToken);
    }

    public interface IEasyTierRuntime
    {
        bool IsInstalled { get; }

        Task InstallAsync(CancellationToken cancellationToken);

        Task<IEasyTierInstance> StartHostAsync(EasyTierHostConfig config, CancellationToken cancellationToken);

        Task<IEasyTierInstance> StartGuestAsync(EasyTierGuestConfig config, CancellationToken cancellationToken);
    }

    internal static class EasyTierProtocolHelpers
    {
        public const string DefaultReleaseVersion = "v2.4.5";
        public const string HostVirtualIpv4 = "10.144.144.1";
        public const string HostnamePrefix = "scaffolding-mc-server-";

        public static readonly string[] DefaultPublicNodes =
        {
            "tcp://public.easytier.top:11010",
            "tcp://public2.easytier.cn:54321",
            "https://etnode.zkitefly.eu.org/node1",
            "https://etnode.zkitefly.eu.org/node2",
        };

        public static ScaffoldingConnectionDifficulty CalculateDifficulty(EasyTierNatType local, EasyTierNatType remote)
        {
            if (local == EasyTierNatType.OpenInternet || remote == EasyTierNatType.OpenInternet)
            {
                return ScaffoldingConnectionDifficulty.Easiest;
            }

            if (local == EasyTierNatType.NoPat || remote == EasyTierNatType.NoPat
                || local == EasyTierNatType.FullCone || remote == EasyTierNatType.FullCone)
            {
                return ScaffoldingConnectionDifficulty.Simple;
            }

            if (local == EasyTierNatType.Restricted || remote == EasyTierNatType.Restricted
                || local == EasyTierNatType.PortRestricted || remote == EasyTierNatType.PortRestricted)
            {
                return ScaffoldingConnectionDifficulty.Medium;
            }

            return ScaffoldingConnectionDifficulty.Tough;
        }

        public static EasyTierNatType ParseNatType(string value)
        {
            switch (value ?? string.Empty)
            {
                case "OpenInternet":
                    return EasyTierNatType.OpenInternet;
                case "NoPat":
                    return EasyTierNatType.NoPat;
                case "FullCone":
                    return EasyTierNatType.FullCone;
                case "Restricted":
                    return EasyTierNatType.Restricted;
                case "PortRestricted":
                    return EasyTierNatType.PortRestricted;
                case "Symmetric":
                    return EasyTierNatType.Symmetric;
                case "SymUdpFirewall":
                    return EasyTierNatType.SymmetricUdpWall;
                case "SymmetricEasyInc":
                    return EasyTierNatType.SymmetricEasyIncrease;
                case "SymmetricEasyDec":
                    return EasyTierNatType.SymmetricEasyDecrease;
                default:
                    return EasyTierNatType.Unknown;
            }
        }

        public static IList<EasyTierPeer> ParsePeersJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            JNode root;
            try
            {
                root = JNode.Parse(json);
            }
            catch (FormatException)
            {
                return null;
            }

            if (root == null || root.Type != JNodeType.Array)
            {
                return null;
            }

            var peers = new List<EasyTierPeer>(root.Count);
            for (int i = 0; i < root.Count; i++)
            {
                JNode item = root.Get(i);
                if (item == null || item.Type != JNodeType.Object)
                {
                    continue;
                }

                JNode hostnameNode = item["hostname"];
                if (hostnameNode == null || hostnameNode.Type != JNodeType.String)
                {
                    continue;
                }

                IPAddress ipv4 = null;
                JNode ipv4Node = item["ipv4"];
                if (ipv4Node != null && ipv4Node.Type == JNodeType.String)
                {
                    string rawIp = ipv4Node.AsString();
                    int slash = rawIp.IndexOf('/');
                    if (slash > 0)
                    {
                        rawIp = rawIp.Substring(0, slash);
                    }

                    IPAddress parsed;
                    if (IPAddress.TryParse(rawIp, out parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                    {
                        ipv4 = parsed;
                    }
                }

                JNode costNode = item["cost"];
                bool isLocal = costNode != null
                    && costNode.Type == JNodeType.String
                    && string.Equals(costNode.AsString(), "Local", StringComparison.OrdinalIgnoreCase);

                JNode natNode = item["nat_type"];
                EasyTierNatType nat = natNode != null && natNode.Type == JNodeType.String
                    ? ParseNatType(natNode.AsString())
                    : EasyTierNatType.Unknown;

                peers.Add(new EasyTierPeer
                {
                    Hostname = hostnameNode.AsString(),
                    Ipv4 = ipv4,
                    IsLocal = isLocal,
                    NatType = nat,
                });
            }

            return peers;
        }

        public static bool TryParseScaffoldingServerPort(string hostname, out int port)
        {
            port = 0;
            if (string.IsNullOrEmpty(hostname)
                || !hostname.StartsWith(HostnamePrefix, StringComparison.Ordinal))
            {
                return false;
            }

            string suffix = hostname.Substring(HostnamePrefix.Length);
            int parsed;
            if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
                || parsed <= 1024
                || parsed > 65535)
            {
                return false;
            }

            port = parsed;
            return true;
        }

        public static string BuildDefaultDownloadUrl(bool isWindows, bool isMac, bool isLinux, string arch)
        {
            string platformPart = null;
            if (isWindows)
            {
                platformPart = string.Equals(arch, "arm64", StringComparison.OrdinalIgnoreCase)
                    ? "windows-arm64"
                    : "windows-x86_64";
            }
            else if (isMac)
            {
                platformPart = string.Equals(arch, "arm64", StringComparison.OrdinalIgnoreCase)
                    ? "macos-aarch64"
                    : "macos-x86_64";
            }
            else if (isLinux)
            {
                platformPart = string.Equals(arch, "arm64", StringComparison.OrdinalIgnoreCase)
                    ? "linux-aarch64"
                    : "linux-x86_64";
            }

            if (platformPart == null)
            {
                return null;
            }

            return "https://github.com/EasyTier/EasyTier/releases/download/"
                + DefaultReleaseVersion
                + "/easytier-"
                + platformPart
                + "-"
                + DefaultReleaseVersion
                + ".zip";
        }

        public static string BuildHostConfig(EasyTierHostConfig config)
        {
            var builder = new StringBuilder();
            builder.Append("hostname = ").AppendLine(QuoteToml(HostnamePrefix + config.ScaffoldingPort.ToString(CultureInfo.InvariantCulture)));
            builder.Append("ipv4 = ").AppendLine(QuoteToml(HostVirtualIpv4));
            AppendCommonConfig(builder);
            builder.Append("tcp_whitelist = [")
                .Append(QuoteToml(config.ScaffoldingPort.ToString(CultureInfo.InvariantCulture)))
                .Append(", ")
                .Append(QuoteToml(config.MinecraftPort.ToString(CultureInfo.InvariantCulture)))
                .AppendLine("]");
            builder.Append("udp_whitelist = [")
                .Append(QuoteToml(config.MinecraftPort.ToString(CultureInfo.InvariantCulture)))
                .AppendLine("]");
            AppendConfigTables(builder, config.RoomCode, config.PublicNodes);
            return builder.ToString();
        }

        public static string BuildGuestConfig(EasyTierGuestConfig config)
        {
            var builder = new StringBuilder();
            builder.AppendLine("dhcp = true");
            AppendCommonConfig(builder);
            builder.AppendLine("tcp_whitelist = [\"0\"]");
            builder.AppendLine("udp_whitelist = [\"0\"]");
            AppendConfigTables(builder, config.RoomCode, config.PublicNodes);
            return builder.ToString();
        }

        public static int AllocateFreeTcpPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        public static bool CanBindPort(int port)
        {
            if (port < 1 || port > 65535)
            {
                return false;
            }

            try
            {
                var listener = new TcpListener(IPAddress.Any, port);
                listener.Start();
                listener.Stop();
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }

        public static string JoinCommandLine(IList<string> arguments)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < arguments.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(QuoteArgument(arguments[i]));
            }

            return builder.ToString();
        }

        public static string QuoteArgument(string value)
        {
            if (value == null)
            {
                value = string.Empty;
            }

            bool needsQuotes = value.Length == 0;
            for (int i = 0; !needsQuotes && i < value.Length; i++)
            {
                if (char.IsWhiteSpace(value[i]) || value[i] == '"')
                {
                    needsQuotes = true;
                }
            }

            if (!needsQuotes)
            {
                return value;
            }

            var builder = new StringBuilder();
            builder.Append('"');
            int backslashes = 0;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    builder.Append('\\', (backslashes * 2) + 1);
                    builder.Append('"');
                    backslashes = 0;
                    continue;
                }

                builder.Append('\\', backslashes);
                backslashes = 0;
                builder.Append(c);
            }

            builder.Append('\\', backslashes * 2);
            builder.Append('"');
            return builder.ToString();
        }

        private static void AppendCommonConfig(StringBuilder builder)
        {
            builder.AppendLine("listeners = [\"udp://0.0.0.0:0\", \"tcp://0.0.0.0:0\"]");
        }

        private static void AppendConfigTables(StringBuilder builder, ScaffoldingRoomCode roomCode, IList<string> publicNodes)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (publicNodes != null)
            {
                for (int i = 0; i < publicNodes.Count; i++)
                {
                    string node = (publicNodes[i] ?? string.Empty).Trim();
                    if (node.Length > 0 && seen.Add(node))
                    {
                        builder.AppendLine().AppendLine("[[peer]]");
                        builder.Append("uri = ").AppendLine(QuoteToml(node));
                    }
                }
            }

            for (int i = 0; i < DefaultPublicNodes.Length; i++)
            {
                if (seen.Add(DefaultPublicNodes[i]))
                {
                    builder.AppendLine().AppendLine("[[peer]]");
                    builder.Append("uri = ").AppendLine(QuoteToml(DefaultPublicNodes[i]));
                }
            }

            builder.AppendLine().AppendLine("[network_identity]");
            builder.Append("network_name = ").AppendLine(QuoteToml(roomCode.NetworkName));
            builder.Append("network_secret = ").AppendLine(QuoteToml(roomCode.NetworkSecret));
            builder.AppendLine().AppendLine("[flags]");
            builder.AppendLine("no_tun = true");
            builder.AppendLine("data_compress_algo = 1");
            builder.AppendLine("multi_thread = true");
            builder.AppendLine("latency_first = true");
            builder.AppendLine("enable_kcp_proxy = true");
        }

        private static string QuoteToml(string value)
        {
            var builder = new StringBuilder("\"");
            foreach (char c in value ?? string.Empty)
            {
                switch (c)
                {
                    case '\\': builder.Append("\\\\"); break;
                    case '"': builder.Append("\\\""); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\t': builder.Append("\\t"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\r': builder.Append("\\r"); break;
                    default:
                        if (c < 0x20 || c == 0x7f)
                        {
                            builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }

            return builder.Append('"').ToString();
        }
    }

    public sealed class EasyTierProcessRuntime : IEasyTierRuntime
    {
        public const string PathSettingKey = "multiplayer.easyTierPath";
        public const string DownloadUrlSettingKey = "multiplayer.easyTierDownloadUrl";
        public const string DownloadSha256SettingKey = "multiplayer.easyTierDownloadSha256";
        public const string PublicNodesSettingKey = "multiplayer.publicNodes";
        private const long MaxExtractedBinaryBytes = 128L * 1024L * 1024L;

        private readonly SettingsStore _settings;
        private readonly Downloader _downloader;
        private readonly string _installDirectory;
        private readonly SemaphoreSlim _installGate = new SemaphoreSlim(1, 1);

        public EasyTierProcessRuntime(SettingsStore settings, Downloader downloader)
            : this(settings, downloader, Path.Combine(AppPaths.ConfigDir, "easytier"))
        {
        }

        public EasyTierProcessRuntime(SettingsStore settings, Downloader downloader, string installDirectory)
        {
            if (string.IsNullOrWhiteSpace(installDirectory))
            {
                throw new ArgumentNullException("installDirectory");
            }

            _settings = settings;
            _downloader = downloader;
            _installDirectory = Path.GetFullPath(installDirectory);
        }

        public string InstallDirectory
        {
            get { return _installDirectory; }
        }

        public bool IsInstalled
        {
            get
            {
                string corePath;
                string cliPath;
                try
                {
                    return TryResolveBinaries(out corePath, out cliPath);
                }
                catch (MultiplayerException)
                {
                    return false;
                }
            }
        }

        public async Task InstallAsync(CancellationToken cancellationToken)
        {
            await _installGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (IsInstalled)
                {
                    return;
                }

                string url = ResolveDownloadUrl();
                if (string.IsNullOrWhiteSpace(url) || _downloader == null)
                {
                    throw new MultiplayerException(MultiplayerError.Unsupported, L.MultiplayerUi.BackendUnavailable);
                }

                ValidateDownloadUrl(url);
                string expectedSha256 = ResolveExpectedSha256(url);
                Directory.CreateDirectory(_installDirectory);
                string archivePath = Path.Combine(_installDirectory, "easytier-download-" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    var item = new DownloadItem
                    {
                        LocalPath = archivePath,
                        UseMirror = false,
                    };
                    item.Urls.Add(url);
                    await _downloader.DownloadFileAsync(item, new DownloadOptions(), cancellationToken).ConfigureAwait(false);
                    VerifyArchiveSha256(archivePath, expectedSha256);
                    ExtractBinariesFromZip(archivePath, _installDirectory);
                }
                finally
                {
                    if (File.Exists(archivePath))
                    {
                        try
                        {
                            File.Delete(archivePath);
                        }
                        catch (IOException)
                        {
                        }
                    }
                }

                if (!IsInstalled)
                {
                    throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse);
                }
            }
            finally
            {
                _installGate.Release();
            }
        }

        public Task<IEasyTierInstance> StartHostAsync(EasyTierHostConfig config, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }

            string corePath;
            string cliPath;
            if (!TryResolveBinaries(out corePath, out cliPath))
            {
                throw new MultiplayerException(MultiplayerError.Unsupported, L.MultiplayerUi.BackendUnavailable);
            }

            int rpcPort = EasyTierProtocolHelpers.AllocateFreeTcpPort();
            var hostConfig = new EasyTierHostConfig
            {
                RoomCode = config.RoomCode,
                ScaffoldingPort = config.ScaffoldingPort,
                MinecraftPort = config.MinecraftPort,
                PublicNodes = MergeConfiguredPublicNodes(config.PublicNodes),
            };
            string configText = EasyTierProtocolHelpers.BuildHostConfig(hostConfig);
            IEasyTierInstance instance = EasyTierProcessInstance.Start(corePath, cliPath, configText, rpcPort, _installDirectory);
            return Task.FromResult(instance);
        }

        public Task<IEasyTierInstance> StartGuestAsync(EasyTierGuestConfig config, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }

            string corePath;
            string cliPath;
            if (!TryResolveBinaries(out corePath, out cliPath))
            {
                throw new MultiplayerException(MultiplayerError.Unsupported, L.MultiplayerUi.BackendUnavailable);
            }

            int rpcPort = EasyTierProtocolHelpers.AllocateFreeTcpPort();
            var guestConfig = new EasyTierGuestConfig
            {
                RoomCode = config.RoomCode,
                PublicNodes = MergeConfiguredPublicNodes(config.PublicNodes),
            };
            string configText = EasyTierProtocolHelpers.BuildGuestConfig(guestConfig);
            IEasyTierInstance instance = EasyTierProcessInstance.Start(corePath, cliPath, configText, rpcPort, _installDirectory);
            return Task.FromResult(instance);
        }

        internal static void ExtractBinariesFromZip(string archivePath, string targetDirectory)
        {
            string coreFileName = CoreBinaryName();
            string cliFileName = CliBinaryName();
            Directory.CreateDirectory(targetDirectory);
            using (ZipArchive archive = ZipFile.OpenRead(archivePath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        continue;
                    }

                    bool isCore = string.Equals(entry.Name, coreFileName, StringComparison.OrdinalIgnoreCase);
                    bool isCli = string.Equals(entry.Name, cliFileName, StringComparison.OrdinalIgnoreCase);
                    bool isPacket = PlatformInfo.IsWindows && string.Equals(entry.Name, "Packet.dll", StringComparison.OrdinalIgnoreCase);
                    bool isWintun = PlatformInfo.IsWindows && string.Equals(entry.Name, "wintun.dll", StringComparison.OrdinalIgnoreCase);
                    if (!isCore && !isCli && !isPacket && !isWintun)
                    {
                        continue;
                    }

                    string destination = Path.Combine(targetDirectory, isCore ? coreFileName : isCli ? cliFileName : entry.Name);
                    string tempPath = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        ExtractEntryWithLimit(entry, tempPath, MaxExtractedBinaryBytes);
                        PlatformInfo.SetExecutable(tempPath);
                        ScaffoldingIdentityStore.ReplaceAtomically(tempPath, destination);
                    }
                    finally
                    {
                        if (File.Exists(tempPath))
                        {
                            try
                            {
                                File.Delete(tempPath);
                            }
                            catch (IOException)
                            {
                            }
                        }
                    }
                }
            }
        }

        internal bool TryResolveBinaries(out string corePath, out string cliPath)
        {
            string configured = _settings == null ? null : _settings.GetString(PathSettingKey, null);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                string trimmed = configured.Trim();
                if (Directory.Exists(trimmed))
                {
                    return TryResolveFromDirectory(trimmed, out corePath, out cliPath);
                }

                if (File.Exists(trimmed))
                {
                    string fullCorePath = Path.GetFullPath(trimmed);
                    string fileName = Path.GetFileName(fullCorePath);
                    string baseName = string.Equals(Path.GetExtension(fileName), ".exe", StringComparison.OrdinalIgnoreCase)
                        ? Path.GetFileNameWithoutExtension(fileName)
                        : fileName;
                    string dir = Path.GetDirectoryName(fullCorePath);
                    string siblingCli = Path.Combine(dir ?? ".", CliBinaryName());
                    bool isCoreName = string.Equals(baseName, "easytier-core", StringComparison.OrdinalIgnoreCase);
                    bool sameAsCli = string.Equals(fullCorePath, Path.GetFullPath(siblingCli), StringComparison.OrdinalIgnoreCase);
                    if (!isCoreName || sameAsCli || !File.Exists(siblingCli) || !HasWindowsNativeDependencies(dir))
                    {
                        throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.CoreBinaryInvalid);
                    }

                    corePath = fullCorePath;
                    cliPath = siblingCli;
                    return true;
                }

                corePath = null;
                cliPath = null;
                return false;
            }

            return TryResolveFromDirectory(_installDirectory, out corePath, out cliPath);
        }

        private static bool TryResolveFromDirectory(string directory, out string corePath, out string cliPath)
        {
            string candidateCore = Path.Combine(directory, CoreBinaryName());
            string candidateCli = Path.Combine(directory, CliBinaryName());
            if (File.Exists(candidateCore) && File.Exists(candidateCli) && HasWindowsNativeDependencies(directory))
            {
                corePath = candidateCore;
                cliPath = candidateCli;
                return true;
            }

            corePath = null;
            cliPath = null;
            return false;
        }

        private static bool HasWindowsNativeDependencies(string directory)
        {
            return !PlatformInfo.IsWindows
                || (File.Exists(Path.Combine(directory, "Packet.dll")) && File.Exists(Path.Combine(directory, "wintun.dll")));
        }

        internal static void ValidateDownloadUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse);
            }

            if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback)
            {
                return;
            }

            throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse);
        }

        internal static void VerifyArchiveSha256(string archivePath, string expectedSha256)
        {
            string normalized = (expectedSha256 ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized.Length != 64)
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse);
            }

            string actual;
            using (var sha = SHA256.Create())
            using (var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                actual = ScaffoldingIdentityStore.ToLowerHex(sha.ComputeHash(stream));
            }

            if (!string.Equals(actual, normalized, StringComparison.Ordinal))
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.EasyTierHashMismatch);
            }
        }

        private static void ExtractEntryWithLimit(ZipArchiveEntry entry, string destinationPath, long maxBytes)
        {
            using (Stream source = entry.Open())
            using (var target = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                    {
                        throw new InvalidDataException("EasyTier archive entry exceeds size limit.");
                    }

                    target.Write(buffer, 0, read);
                }
            }
        }

        private string ResolveExpectedSha256(string url)
        {
            string configured = _settings == null ? null : _settings.GetString(DownloadSha256SettingKey, null);
            string value = string.IsNullOrWhiteSpace(configured) ? ResolveOfficialSha256(url) : configured.Trim();
            if (string.IsNullOrEmpty(value) || value.Length != 64 || !IsHex(value))
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.EasyTierHashMissing);
            }

            return value.ToLowerInvariant();
        }

        private static bool IsHex(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            }

            return true;
        }

        internal static string ResolveOfficialSha256(string url)
        {
            const string prefix = "https://github.com/EasyTier/EasyTier/releases/download/v2.4.5/easytier-";
            if (string.IsNullOrEmpty(url) || !url.StartsWith(prefix, StringComparison.Ordinal)) return null;
            switch (url.Substring(prefix.Length))
            {
                case "windows-x86_64-v2.4.5.zip": return "5d67089df8367bf449a1f60dd4edc4f67da5b88db20f92d69a0c2bcddd1e07c5";
                case "windows-arm64-v2.4.5.zip": return "823d796c31a6a90c9a84216fb43433098c5c2d7ad7a0e4b9b7dd07180e0677a2";
                case "macos-x86_64-v2.4.5.zip": return "282abe285e7802c74e2ef1dfb0186c794c371d8350f4f5b1d6ade12031b82333";
                case "macos-aarch64-v2.4.5.zip": return "ddf94b070f84d899504ad154666ea3f0369be6cc4da375a2d98143a312daef01";
                case "linux-x86_64-v2.4.5.zip": return "d33d1fe6e06fae6155ca7a6ea214657de8d29c4edd5e16fb51f128bef29d3aec";
                case "linux-aarch64-v2.4.5.zip": return "df08c842f2ab2b8e9922f13c686a1d0f5a5219775cfdabb3e4a8599c6772201f";
                default: return null;
            }
        }

        private string ResolveDownloadUrl()
        {
            string configured = _settings == null ? null : _settings.GetString(DownloadUrlSettingKey, null);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured.Trim();
            }

            return EasyTierProtocolHelpers.BuildDefaultDownloadUrl(
                PlatformInfo.IsWindows,
                PlatformInfo.IsMac,
                PlatformInfo.IsLinux,
                PlatformInfo.Arch);
        }

        private IList<string> MergeConfiguredPublicNodes(IList<string> requested)
        {
            var merged = new List<string>();
            if (requested != null)
            {
                merged.AddRange(requested);
            }

            string raw = _settings == null ? null : _settings.GetString(PublicNodesSettingKey, null);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                string[] parts = raw.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string node = parts[i].Trim();
                    if (node.Length > 0)
                    {
                        merged.Add(node);
                    }
                }
            }

            return merged;
        }

        private static string CoreBinaryName()
        {
            return PlatformInfo.IsWindows ? "easytier-core.exe" : "easytier-core";
        }

        private static string CliBinaryName()
        {
            return PlatformInfo.IsWindows ? "easytier-cli.exe" : "easytier-cli";
        }

        private sealed class EasyTierProcessInstance : IEasyTierInstance
        {
            private const int CliTimeoutMilliseconds = 5000;

            private readonly Process _process;
            private readonly string _cliPath;
            private readonly string _configPath;
            private readonly int _rpcPort;
            private bool _disposed;

            private EasyTierProcessInstance(Process process, string cliPath, string configPath, int rpcPort)
            {
                _process = process;
                _cliPath = cliPath;
                _configPath = configPath;
                _rpcPort = rpcPort;
            }

            public bool IsAlive
            {
                get
                {
                    if (_disposed)
                    {
                        return false;
                    }

                    try
                    {
                        return !_process.HasExited;
                    }
                    catch (InvalidOperationException)
                    {
                        return false;
                    }
                }
            }

            public static EasyTierProcessInstance Start(
                string corePath,
                string cliPath,
                string configText,
                int rpcPort,
                string configDirectory)
            {
                Directory.CreateDirectory(configDirectory);
                string configPath = Path.Combine(configDirectory, "runtime-" + Guid.NewGuid().ToString("N") + ".toml");
                var arguments = new List<string>
                {
                    "-c",
                    configPath,
                    "-r",
                    rpcPort.ToString(CultureInfo.InvariantCulture),
                };
                var startInfo = new ProcessStartInfo
                {
                    FileName = corePath,
                    Arguments = EasyTierProtocolHelpers.JoinCommandLine(arguments),
                    WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(corePath)),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                Process process;
                try
                {
                    using (new FileStream(configPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                    }

                    if (PlatformInfo.IsWindows) PrivateFileAcl.RestrictToCurrentUser(configPath);
                    else PlatformInfo.RestrictToCurrentUser(configPath);
                    File.WriteAllText(configPath, configText, new UTF8Encoding(false));
                    process = Process.Start(startInfo);
                    if (process == null)
                    {
                        throw new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed);
                    }
                }
                catch
                {
                    DeleteConfigFile(configPath);
                    throw;
                }

                process.OutputDataReceived += (sender, args) =>
                {
                    if (!string.IsNullOrEmpty(args.Data))
                    {
                        Log.Info("easytier: " + args.Data);
                    }
                };
                process.ErrorDataReceived += (sender, args) =>
                {
                    if (!string.IsNullOrEmpty(args.Data))
                    {
                        Log.Warn("easytier: " + args.Data);
                    }
                };
                process.Exited += (sender, args) => DeleteConfigFile(configPath);
                process.EnableRaisingEvents = true;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                return new EasyTierProcessInstance(process, cliPath, configPath, rpcPort);
            }

            public async Task<IList<EasyTierPeer>> GetPeersAsync(CancellationToken cancellationToken)
            {
                if (!IsAlive)
                {
                    return null;
                }

                var args = new List<string>
                {
                    "-p",
                    "127.0.0.1:" + _rpcPort.ToString(CultureInfo.InvariantCulture),
                    "-o",
                    "json",
                    "peer",
                };
                CliResult result = await RunCliAsync(args, cancellationToken).ConfigureAwait(false);
                if (!result.Success)
                {
                    return null;
                }

                return EasyTierProtocolHelpers.ParsePeersJson(result.Stdout);
            }

            public async Task<bool> AddPortForwardsAsync(IList<EasyTierPortForward> forwards, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (forwards == null || forwards.Count == 0)
                {
                    return true;
                }

                if (!IsAlive)
                {
                    return false;
                }

                var pending = new List<EasyTierPortForward>(forwards);
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    if (!IsAlive)
                    {
                        return false;
                    }

                    for (int i = pending.Count - 1; i >= 0; i--)
                    {
                        EasyTierPortForward forward = pending[i];
                        var args = new List<string>
                        {
                            "-p",
                            "127.0.0.1:" + _rpcPort.ToString(CultureInfo.InvariantCulture),
                            "port-forward",
                            "add",
                            forward.Protocol,
                            forward.LocalEndpoint,
                            forward.RemoteEndpoint,
                        };
                        CliResult result = await RunCliAsync(args, cancellationToken).ConfigureAwait(false);
                        if (result.Success)
                        {
                            pending.RemoveAt(i);
                        }
                    }

                    if (pending.Count == 0)
                    {
                        return true;
                    }

                    if (attempt < 2)
                    {
                        await Task.Delay((attempt * 1000) + 500, cancellationToken).ConfigureAwait(false);
                    }
                }

                return false;
            }

            private Task<CliResult> RunCliAsync(IList<string> arguments, CancellationToken cancellationToken)
            {
                return Task.Run(async () =>
                {
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = _cliPath,
                        Arguments = EasyTierProtocolHelpers.JoinCommandLine(arguments),
                        WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(_cliPath)),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };
                    try
                    {
                        using (Process cli = Process.Start(startInfo))
                        {
                            if (cli == null)
                            {
                                return new CliResult(false, string.Empty);
                            }

                            Task<string> stdoutTask = cli.StandardOutput.ReadToEndAsync();
                            Task<string> stderrTask = cli.StandardError.ReadToEndAsync();
                            int elapsed = 0;
                            try
                            {
                                while (!cli.HasExited)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    if (elapsed >= CliTimeoutMilliseconds)
                                    {
                                        PlatformInfo.TerminateProcessTree(cli);
                                        cli.WaitForExit(3000);
                                        return new CliResult(false, string.Empty);
                                    }

                                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                                    elapsed += 100;
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                PlatformInfo.TerminateProcessTree(cli);
                                try
                                {
                                    cli.WaitForExit(3000);
                                }
                                catch (InvalidOperationException)
                                {
                                }

                                throw;
                            }

                            cancellationToken.ThrowIfCancellationRequested();
                            string stdout = stdoutTask.GetAwaiter().GetResult();
                            string stderr = stderrTask.GetAwaiter().GetResult();
                            if (cli.ExitCode != 0 && !string.IsNullOrWhiteSpace(stderr))
                            {
                                Log.Warn("easytier-cli failed: " + stderr.Trim());
                            }

                            return new CliResult(cli.ExitCode == 0, stdout);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("easytier-cli invocation error: " + ex.Message);
                        return new CliResult(false, string.Empty);
                    }
                }, cancellationToken);
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                PlatformInfo.TerminateProcessTree(_process);
                _process.Dispose();
                DeleteConfigFile(_configPath);
            }

            private static void DeleteConfigFile(string path)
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
                catch (UnauthorizedAccessException)
                {
                }
            }

            private struct CliResult
            {
                public CliResult(bool success, string stdout)
                {
                    Success = success;
                    Stdout = stdout;
                }

                public bool Success { get; private set; }

                public string Stdout { get; private set; }
            }
        }
    }
}
