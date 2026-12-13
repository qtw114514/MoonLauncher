using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public enum ScaffoldingSessionState
    {
        Waiting,
        HostScanning,
        HostStarting,
        HostOk,
        GuestConnecting,
        GuestStarting,
        GuestOk,
        Exception,
    }

    public enum ScaffoldingFailureKind
    {
        None,
        HostUnreachable,
        HostDisconnected,
        GuestNetworkCrash,
        HostNetworkCrash,
        MinecraftServerLost,
        InvalidProtocolResponse,
    }

    public enum ScaffoldingConnectionDifficulty
    {
        Unknown,
        Easiest,
        Simple,
        Medium,
        Tough,
    }

    public sealed class ScaffoldingProfile
    {
        public string MachineId { get; internal set; }

        public string Name { get; internal set; }

        public string Vendor { get; internal set; }

        public string Kind { get; internal set; }

        public bool IsMoonLauncher
        {
            get
            {
                return !string.IsNullOrWhiteSpace(Vendor)
                    && Vendor.IndexOf("MoonLauncher", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
    }

    public sealed class ScaffoldingManifestRecord
    {
        public int ProtocolVersion { get; internal set; }

        public string MachineId { get; internal set; }

        public string UserId { get; internal set; }

        public string FileName { get; internal set; }

        public string Sha256 { get; internal set; }

        public long ReceivedAt { get; internal set; }

        public string SavedFile { get; internal set; }
    }

    public sealed class ScaffoldingStateSnapshot
    {
        public ScaffoldingSessionState State { get; internal set; }

        public long Index { get; internal set; }

        public string RoomCode { get; internal set; }

        public string DirectConnectAddress { get; internal set; }

        public ScaffoldingFailureKind FailureKind { get; internal set; }

        public ScaffoldingConnectionDifficulty Difficulty { get; internal set; }

        public IList<ScaffoldingProfile> Profiles { get; internal set; }

        public IList<ScaffoldingManifestRecord> Manifests { get; internal set; }
    }

    public sealed class ScaffoldingModListPayload
    {
        public string FileName { get; set; }

        public byte[] RawBytes { get; set; }
    }

    public interface IScaffoldingP2pService : IDisposable
    {
        bool IsInstalled { get; }

        ScaffoldingStateSnapshot CurrentState { get; }

        event Action<ScaffoldingStateSnapshot> StateChanged;

        Task InstallAsync(CancellationToken cancellationToken);

        Task CreateRoomAsync(string playerName, CancellationToken cancellationToken);

        Task JoinRoomAsync(string roomCode, string playerName, ScaffoldingModListPayload modList, CancellationToken cancellationToken);

        Task CloseRoomAsync(CancellationToken cancellationToken);

        Task ShutdownAsync(CancellationToken cancellationToken);
    }
}
