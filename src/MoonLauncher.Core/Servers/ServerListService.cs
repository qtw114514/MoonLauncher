using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Nbt;

namespace MoonLauncher.Core.Servers
{
    // 读写未压缩 servers.dat；未知 root/server 字段原样保留，保存采用临时文件 + 原子替换
    public sealed class ServerListDocument
    {
        private ServerListDocument(NbtValue root, NbtValue serversNode)
        {
            Root = root;
            ServersNode = serversNode;
        }

        public NbtValue Root { get; private set; }

        public NbtValue ServersNode { get; private set; }

        public List<ServerEntry> Servers { get; private set; }

        public static ServerListDocument CreateEmpty()
        {
            var root = NbtValue.CreateCompound();
            var list = NbtValue.CreateList(NbtTagType.Compound);
            root["servers"] = list;
            return new ServerListDocument(root, list)
            {
                Servers = new List<ServerEntry>(),
            };
        }

        internal static ServerListDocument FromRoot(NbtValue root)
        {
            NbtValue list = root["servers"];
            if (list == null)
            {
                list = NbtValue.CreateList(NbtTagType.Compound);
                root["servers"] = list;
            }
            else if (list.Type != NbtTagType.List
                || (list.Count > 0 && list.ElementType != NbtTagType.Compound))
            {
                throw new InvalidDataException(L.VersionSettings.ServersInvalidFile);
            }

            var entries = new List<ServerEntry>();
            for (int i = 0; i < list.Items.Count; i++)
            {
                NbtValue item = list.Items[i];
                if (item.Type != NbtTagType.Compound)
                {
                    throw new InvalidDataException(L.VersionSettings.ServersInvalidFile);
                }

                entries.Add(new ServerEntry(item));
            }

            return new ServerListDocument(root, list) { Servers = entries };
        }

        public void Add(ServerEntry entry)
        {
            if (entry == null) throw new ArgumentNullException("entry");
            Servers.Add(entry);
            ServersNode.Add(entry.Tag);
        }

        public void RemoveAt(int index)
        {
            if (index < 0 || index >= Servers.Count) return;
            Servers.RemoveAt(index);
            ServersNode.Items.RemoveAt(index);
        }

        public bool Move(int index, int delta)
        {
            int target = index + delta;
            if (index < 0 || index >= Servers.Count || target < 0 || target >= Servers.Count)
            {
                return false;
            }

            ServerEntry entry = Servers[index];
            Servers[index] = Servers[target];
            Servers[target] = entry;
            NbtValue node = ServersNode.Items[index];
            ServersNode.Items[index] = ServersNode.Items[target];
            ServersNode.Items[target] = node;
            return true;
        }

        public bool TryValidate(out string error)
        {
            error = null;
            for (int i = 0; i < Servers.Count; i++)
            {
                ServerEntry entry = Servers[i];
                if (string.IsNullOrWhiteSpace(entry.Name))
                {
                    error = string.Format(L.VersionSettings.ServerNameEmptyFormat, i + 1);
                    return false;
                }

                string addressError;
                if (!ServerAddressValidator.TryValidate(entry.Address, out addressError))
                {
                    error = string.Format(L.VersionSettings.ServerAddressErrorFormat, i + 1, addressError);
                    return false;
                }
            }

            return true;
        }
    }

    public class ServerListService
    {
        public virtual ServerListDocument Load(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Path is required.", "filePath");
            if (!File.Exists(filePath)) return ServerListDocument.CreateEmpty();

            var info = new FileInfo(filePath);
            if (info.Length > NbtCodec.MaxUncompressedBytes)
            {
                throw new InvalidDataException(L.VersionSettings.ServersInvalidFile);
            }

            try
            {
                NbtValue root = NbtCodec.Read(File.ReadAllBytes(filePath));
                return ServerListDocument.FromRoot(root);
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception ex) when (ex is NbtFormatException || ex is EndOfStreamException || ex is IOException)
            {
                throw new InvalidDataException(L.VersionSettings.ServersInvalidFile, ex);
            }
        }

        public virtual void Save(string filePath, ServerListDocument document)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Path is required.", "filePath");
            if (document == null) throw new ArgumentNullException("document");

            string validationError;
            if (!document.TryValidate(out validationError))
            {
                throw new InvalidDataException(validationError);
            }

            byte[] bytes = NbtCodec.Write(document.Root);
            string fullPath = Path.GetFullPath(filePath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string tempPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                if (File.Exists(fullPath))
                {
                    try
                    {
                        File.Replace(tempPath, fullPath, null);
                    }
                    catch (Exception ex) when (ex is PlatformNotSupportedException || ex is UnauthorizedAccessException || ex is IOException)
                    {
                        // 删除目标前先备份，避免替换窗口内丢失唯一有效文件
                        File.Copy(fullPath, fullPath + ".bak", true);
                        File.Delete(fullPath);
                        File.Move(tempPath, fullPath);
                    }
                }
                else
                {
                    File.Move(tempPath, fullPath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                catch (Exception)
                {
                }

                throw;
            }
        }
    }
}
