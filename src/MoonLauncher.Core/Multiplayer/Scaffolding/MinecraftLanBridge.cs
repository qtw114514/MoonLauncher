using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public interface IMinecraftLanScanner : IDisposable
    {
        IList<int> GetDetectedPorts();
    }

    public interface IMinecraftLanBroadcaster : IDisposable
    {
        int Port { get; }
    }

    public interface IMinecraftServerProbe
    {
        Task<bool> IsReachableAsync(int port, CancellationToken cancellationToken);
    }

    public interface IMinecraftLanBridgeFactory
    {
        IMinecraftLanScanner CreateScanner(string excludedMotd);

        IMinecraftLanBroadcaster CreateBroadcaster(int port, string motd);

        IMinecraftServerProbe CreateProbe();
    }

    internal static class MinecraftLanAnnouncement
    {
        public const int MulticastPort = 4445;
        public static readonly IPAddress MulticastV4 = IPAddress.Parse("224.0.2.60");
        public static readonly IPAddress MulticastV6 = IPAddress.Parse("FF75:230::60");

        public static string Format(string motd, int port)
        {
            return "[MOTD]" + (motd ?? string.Empty) + "[/MOTD][AD]" + port.ToString(CultureInfo.InvariantCulture) + "[/AD]";
        }

        public static bool TryParse(string message, out string motd, out int port)
        {
            motd = null;
            port = 0;
            if (string.IsNullOrEmpty(message))
            {
                return false;
            }

            int motdStart = message.IndexOf("[MOTD]", StringComparison.Ordinal);
            int motdEnd = message.IndexOf("[/MOTD]", StringComparison.Ordinal);
            if (motdStart < 0 || motdEnd <= motdStart + 6)
            {
                return false;
            }

            int adStart = message.IndexOf("[AD]", StringComparison.Ordinal);
            int adEnd = message.IndexOf("[/AD]", StringComparison.Ordinal);
            if (adStart < 0 || adEnd <= adStart + 4)
            {
                return false;
            }

            string portText = message.Substring(adStart + 4, adEnd - adStart - 4);
            int parsedPort;
            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out parsedPort)
                || parsedPort < 1
                || parsedPort > 65535)
            {
                return false;
            }

            motd = message.Substring(motdStart + 6, motdEnd - motdStart - 6);
            port = parsedPort;
            return true;
        }

        public static List<IPAddress> CollectLocalBindAddresses()
        {
            var addresses = new List<IPAddress>();
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < interfaces.Length; i++)
                {
                    NetworkInterface nic = interfaces[i];
                    if (nic.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }

                    UnicastIPAddressInformationCollection unicasts = nic.GetIPProperties().UnicastAddresses;
                    for (int j = 0; j < unicasts.Count; j++)
                    {
                        IPAddress addr = unicasts[j].Address;
                        if (addr.AddressFamily == AddressFamily.InterNetwork)
                        {
                            byte[] bytes = addr.GetAddressBytes();
                            bool isVirtualSubnet = bytes[0] == 10 && bytes[1] == 144 && bytes[2] == 144;
                            if (!isVirtualSubnet && !IPAddress.IsLoopback(addr) && !addr.Equals(IPAddress.Any))
                            {
                                addresses.Add(addr);
                            }
                        }
                        else if (addr.AddressFamily == AddressFamily.InterNetworkV6)
                        {
                            if (!IPAddress.IsLoopback(addr) && !addr.Equals(IPAddress.IPv6Any))
                            {
                                addresses.Add(addr);
                            }
                        }
                    }
                }
            }
            catch (NetworkInformationException)
            {
            }

            addresses.Add(IPAddress.Any);
            addresses.Add(IPAddress.IPv6Any);
            return addresses;
        }
    }

    internal sealed class DefaultMinecraftLanBridgeFactory : IMinecraftLanBridgeFactory
    {
        public IMinecraftLanScanner CreateScanner(string excludedMotd)
        {
            return new MinecraftLanScanner(excludedMotd);
        }

        public IMinecraftLanBroadcaster CreateBroadcaster(int port, string motd)
        {
            return new MinecraftLanBroadcaster(port, motd);
        }

        public IMinecraftServerProbe CreateProbe()
        {
            return new MinecraftServerProbe();
        }
    }

    internal sealed class MinecraftLanScanner : IMinecraftLanScanner
    {
        private const int ExpiryMilliseconds = 5000;
        internal const int ReceiveTimeoutMilliseconds = 100;
        internal const int SocketRetryMilliseconds = 1500;

        private readonly string _excludedMotd;
        private readonly object _gate = new object();
        private readonly List<KeyValuePair<int, long>> _ports = new List<KeyValuePair<int, long>>();
        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        private readonly Thread _worker;
        private bool _disposed;

        public MinecraftLanScanner(string excludedMotd)
        {
            _excludedMotd = excludedMotd ?? string.Empty;
            _worker = new Thread(RunLoop) { IsBackground = true, Name = "ScaffoldingLanScanner" };
            _worker.Start();
        }

        public IList<int> GetDetectedPorts()
        {
            lock (_gate)
            {
                PruneExpiredLocked(Environment.TickCount);
                var result = new List<int>(_ports.Count);
                for (int i = 0; i < _ports.Count; i++)
                {
                    result.Add(_ports[i].Key);
                }

                return result;
            }
        }

        private void RunLoop()
        {
            List<Socket> sockets = CreateScanSockets();
            long lastSocketAttempt = Environment.TickCount;
            var buffer = new byte[8192];
            try
            {
                while (!_shutdown.IsCancellationRequested)
                {
                    if (sockets.Count == 0)
                    {
                        long now = Environment.TickCount;
                        if (unchecked(now - lastSocketAttempt) >= SocketRetryMilliseconds)
                        {
                            lastSocketAttempt = now;
                            sockets = CreateScanSockets();
                            continue;
                        }

                        _shutdown.Token.WaitHandle.WaitOne(200);
                        continue;
                    }

                    lastSocketAttempt = Environment.TickCount;
                    for (int i = 0; i < sockets.Count && !_shutdown.IsCancellationRequested; i++)
                    {
                        bool firstRead = true;
                        while (!_shutdown.IsCancellationRequested)
                        {
                            try
                            {
                                if (!firstRead && !sockets[i].Poll(0, SelectMode.SelectRead))
                                {
                                    break;
                                }

                                firstRead = false;
                                EndPoint remote = sockets[i].AddressFamily == AddressFamily.InterNetworkV6
                                    ? (EndPoint)new IPEndPoint(IPAddress.IPv6Any, 0)
                                    : new IPEndPoint(IPAddress.Any, 0);
                                int received = sockets[i].ReceiveFrom(buffer, ref remote);
                                if (received <= 0)
                                {
                                    break;
                                }

                                string text = Encoding.UTF8.GetString(buffer, 0, received);
                                string motd;
                                int port;
                                if (MinecraftLanAnnouncement.TryParse(text, out motd, out port)
                                    && !string.Equals(motd, _excludedMotd, StringComparison.Ordinal))
                                {
                                    RecordPort(port);
                                }
                            }
                            catch (SocketException)
                            {
                                break;
                            }
                            catch (ObjectDisposedException)
                            {
                                return;
                            }
                        }
                    }

                    lock (_gate)
                    {
                        PruneExpiredLocked(Environment.TickCount);
                    }
                }
            }
            finally
            {
                for (int i = 0; i < sockets.Count; i++)
                {
                    try
                    {
                        sockets[i].Dispose();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }
            }
        }

        private static List<Socket> CreateScanSockets()
        {
            var sockets = new List<Socket>();
            List<IPAddress> addresses = MinecraftLanAnnouncement.CollectLocalBindAddresses();
            for (int i = 0; i < addresses.Count; i++)
            {
                IPAddress addr = addresses[i];
                Socket socket = null;
                try
                {
                    if (addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        socket.Bind(new IPEndPoint(addr, MinecraftLanAnnouncement.MulticastPort));
                        socket.SetSocketOption(
                            SocketOptionLevel.IP,
                            SocketOptionName.AddMembership,
                            new MulticastOption(MinecraftLanAnnouncement.MulticastV4, addr));
                        socket.ReceiveTimeout = ReceiveTimeoutMilliseconds;
                        sockets.Add(socket);
                    }
                    else if (addr.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
                        socket.DualMode = false;
                        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        socket.Bind(new IPEndPoint(addr, MinecraftLanAnnouncement.MulticastPort));
                        IPv6MulticastOption v6Option = addr.ScopeId > 0
                            ? new IPv6MulticastOption(MinecraftLanAnnouncement.MulticastV6, addr.ScopeId)
                            : new IPv6MulticastOption(MinecraftLanAnnouncement.MulticastV6);
                        socket.SetSocketOption(
                            SocketOptionLevel.IPv6,
                            SocketOptionName.AddMembership,
                            v6Option);
                        socket.ReceiveTimeout = ReceiveTimeoutMilliseconds;
                        sockets.Add(socket);
                    }
                }
                catch (SocketException)
                {
                    if (socket != null)
                    {
                        socket.Dispose();
                    }
                }
            }

            return sockets;
        }

        private void RecordPort(int port)
        {
            lock (_gate)
            {
                long now = Environment.TickCount;
                for (int i = _ports.Count - 1; i >= 0; i--)
                {
                    if (_ports[i].Key == port)
                    {
                        _ports.RemoveAt(i);
                    }
                }

                _ports.Add(new KeyValuePair<int, long>(port, now));
            }
        }

        private void PruneExpiredLocked(long now)
        {
            for (int i = _ports.Count - 1; i >= 0; i--)
            {
                long elapsed = unchecked((int)(now - _ports[i].Value));
                if (elapsed < 0 || elapsed >= ExpiryMilliseconds)
                {
                    _ports.RemoveAt(i);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _shutdown.Cancel();
            _worker.Join(1500);
            _shutdown.Dispose();
        }
    }

    internal sealed class MinecraftLanBroadcaster : IMinecraftLanBroadcaster
    {
        private const int BroadcastIntervalMilliseconds = 1500;

        private readonly string _motd;
        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        private readonly Thread _worker;
        private bool _disposed;

        public MinecraftLanBroadcaster(int port, string motd)
        {
            Port = port;
            _motd = motd ?? string.Empty;
            _worker = new Thread(RunLoop) { IsBackground = true, Name = "ScaffoldingLanBroadcaster" };
            _worker.Start();
        }

        public int Port { get; private set; }

        private void RunLoop()
        {
            List<KeyValuePair<Socket, IPEndPoint>> targets = CreateBroadcastSockets();
            byte[] payload = Encoding.UTF8.GetBytes(MinecraftLanAnnouncement.Format(_motd, Port));
            try
            {
                while (!_shutdown.IsCancellationRequested)
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        try
                        {
                            targets[i].Key.SendTo(payload, targets[i].Value);
                        }
                        catch (SocketException)
                        {
                        }
                        catch (ObjectDisposedException)
                        {
                            return;
                        }
                    }

                    if (_shutdown.Token.WaitHandle.WaitOne(BroadcastIntervalMilliseconds))
                    {
                        break;
                    }
                }
            }
            finally
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    try
                    {
                        targets[i].Key.Dispose();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }
            }
        }

        private static List<KeyValuePair<Socket, IPEndPoint>> CreateBroadcastSockets()
        {
            var targets = new List<KeyValuePair<Socket, IPEndPoint>>();
            var targetV4 = new IPEndPoint(MinecraftLanAnnouncement.MulticastV4, MinecraftLanAnnouncement.MulticastPort);
            var targetV6 = new IPEndPoint(MinecraftLanAnnouncement.MulticastV6, MinecraftLanAnnouncement.MulticastPort);
            List<IPAddress> addresses = MinecraftLanAnnouncement.CollectLocalBindAddresses();
            for (int i = 0; i < addresses.Count; i++)
            {
                IPAddress addr = addresses[i];
                Socket socket = null;
                try
                {
                    if (addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                        socket.Bind(new IPEndPoint(addr, 0));
                        socket.EnableBroadcast = true;
                        socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 4);
                        socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastLoopback, true);
                        targets.Add(new KeyValuePair<Socket, IPEndPoint>(socket, targetV4));
                    }
                    else if (addr.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
                        socket.Bind(new IPEndPoint(addr, 0));
                        socket.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.MulticastLoopback, true);
                        targets.Add(new KeyValuePair<Socket, IPEndPoint>(socket, targetV6));
                    }
                }
                catch (SocketException)
                {
                    if (socket != null)
                    {
                        socket.Dispose();
                    }
                }
            }

            return targets;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _shutdown.Cancel();
            _worker.Join(1500);
            _shutdown.Dispose();
        }
    }

    internal sealed class MinecraftServerProbe : IMinecraftServerProbe
    {
        private const int ProbeTimeoutMilliseconds = 5000;
        private const byte LegacyPingByte = 0xFE;
        private const byte LegacyKickResponseByte = 0xFF;

        public async Task<bool> IsReachableAsync(int port, CancellationToken cancellationToken)
        {
            if (port < 1 || port > 65535)
            {
                return false;
            }

            using (var client = new TcpClient(AddressFamily.InterNetwork))
            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutCts.CancelAfter(ProbeTimeoutMilliseconds);
                try
                {
                    using (timeoutCts.Token.Register(() =>
                    {
                        try
                        {
                            client.Close();
                        }
                        catch (ObjectDisposedException)
                        {
                        }
                    }))
                    {
                        await client.ConnectAsync(IPAddress.Loopback, port).ConfigureAwait(false);
                        using (NetworkStream stream = client.GetStream())
                        {
                            var request = new[] { LegacyPingByte };
                            await stream.WriteAsync(request, 0, 1, timeoutCts.Token).ConfigureAwait(false);
                            await stream.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
                            var response = new byte[1];
                            int read = await stream.ReadAsync(response, 0, 1, timeoutCts.Token).ConfigureAwait(false);
                            return read >= 1 && response[0] == LegacyKickResponseByte;
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }
    }
}
