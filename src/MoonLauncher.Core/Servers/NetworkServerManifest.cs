using System;
using System.Collections.Generic;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Servers
{
    public enum NetworkServerSource
    {
        Network = 0,
        Custom = 1,
        Mclists = 2,
    }

    public sealed class NetworkServerSeed
    {
        public string Name { get; set; }

        public string SourceUrl { get; set; }

        public string ListedVersion { get; set; }

        public string Host { get; set; }

        public int Port { get; set; }

        public string Description { get; set; }

        public string Category { get; set; }

        public int SitePlayers { get; set; }

        public bool? VerifiedOnlineMode { get; set; }

        public NetworkServerSource Source { get; set; }

        public string AddressDisplay
        {
            get
            {
                if (Port == MinecraftServerPinger.DefaultPort)
                {
                    return Host ?? string.Empty;
                }

                return (Host ?? string.Empty) + ":" + Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }

    public static class NetworkServerManifest
    {
        public const string EmbeddedManifestJson = "{\"servers\":[" +
            "{\"name\":\"Hypixel\",\"host\":\"mc.hypixel.net\",\"port\":25565,\"description\":\"Minigames network\",\"onlineMode\":true}," +
            "{\"name\":\"2b2t\",\"host\":\"2b2t.org\",\"port\":25565,\"description\":\"Anarchy\",\"onlineMode\":true}," +
            "{\"name\":\"MCC Island\",\"host\":\"play.mccisland.net\",\"port\":25565,\"description\":\"MCC Island network\",\"onlineMode\":true}," +
            "{\"name\":\"CubeCraft\",\"host\":\"play.cubecraft.net\",\"port\":25565,\"description\":\"Minigames network\",\"onlineMode\":true}]}";

        public static bool TryParse(string json, out List<NetworkServerSeed> servers)
        {
            servers = new List<NetworkServerSeed>();
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            JNode root;
            try
            {
                root = JNode.Parse(json);
            }
            catch (Exception)
            {
                return false;
            }

            if (root == null || root.Type != JNodeType.Object)
            {
                return false;
            }

            JNode list = root["servers"];
            if (list == null || list.Type != JNodeType.Array)
            {
                return false;
            }

            for (int i = 0; i < list.Count; i++)
            {
                JNode item = list.Get(i);
                if (item == null || item.Type != JNodeType.Object)
                {
                    continue;
                }

                NetworkServerSeed seed = TryParseSeed(item);
                if (seed != null)
                {
                    servers.Add(seed);
                }
            }

            return true;
        }

        public static NetworkServerSeed TryParseSeed(JNode item)
        {
            string host = NodeString(item["host"]);
            if (string.IsNullOrWhiteSpace(host))
            {
                string address = NodeString(item["address"]);
                if (string.IsNullOrWhiteSpace(address))
                {
                    return null;
                }

                host = address;
            }

            host = host.Trim();
            int port = (int)NodeNumber(item["port"]);
            if (port <= 0 || port > 65535)
            {
                int splitPort;
                string splitHost = ServerAddressSplitter.TrySplitHostAndPort(host, out splitPort);
                if (splitHost == null)
                {
                    return null;
                }

                host = splitHost;
                port = splitPort;
            }

            string error;
            if (!ServerAddressValidator.TryValidate(host, out error))
            {
                return null;
            }

            string name = NodeString(item["name"]);
            var seed = new NetworkServerSeed
            {
                Name = string.IsNullOrWhiteSpace(name) ? host : name.Trim(),
                Host = host,
                Port = port,
                Description = NodeString(item["description"]) ?? string.Empty,
                Source = NetworkServerSource.Network,
            };

            JNode onlineMode = item["onlineMode"];
            if (onlineMode != null && onlineMode.Type == JNodeType.Bool)
            {
                seed.VerifiedOnlineMode = onlineMode.AsBool();
            }

            return seed;
        }

        private static string NodeString(JNode node)
        {
            return node != null && node.Type == JNodeType.String ? node.AsString() : null;
        }

        private static double NodeNumber(JNode node)
        {
            return node != null && node.Type == JNodeType.Number ? node.AsNumber() : 0;
        }
    }
}
