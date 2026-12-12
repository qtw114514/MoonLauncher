using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public sealed class ScaffoldingIdentityStore
    {
        public const int IdHexLength = 32;
        private const int IdByteLength = 16;

        private readonly string _directory;
        private readonly object _gate = new object();
        private string _machineId;
        private string _userId;

        public ScaffoldingIdentityStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentNullException("directory");
            }

            _directory = Path.GetFullPath(directory);
        }

        public string DirectoryPath
        {
            get { return _directory; }
        }

        public string GetOrCreateMachineId()
        {
            lock (_gate)
            {
                if (!IsLowerHex(_machineId, IdHexLength))
                {
                    _machineId = LoadOrCreateId(Path.Combine(_directory, "machine-id"));
                }

                return _machineId;
            }
        }

        public string GetOrCreateUserId()
        {
            lock (_gate)
            {
                if (!IsLowerHex(_userId, IdHexLength))
                {
                    _userId = LoadOrCreateId(Path.Combine(_directory, "user-id"));
                }

                return _userId;
            }
        }

        public static string LoadOrCreateId(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentNullException("path");
            }

            try
            {
                if (File.Exists(path))
                {
                    byte[] existing = File.ReadAllBytes(path);
                    if (existing.Length == IdHexLength)
                    {
                        string text = Encoding.ASCII.GetString(existing);
                        if (IsLowerHex(text, IdHexLength))
                        {
                            return text;
                        }
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            string id = GenerateRandomHex(IdByteLength);
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = Path.Combine(directory ?? ".", "." + Path.GetFileName(path) + "-" + id + ".tmp");
            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = Encoding.ASCII.GetBytes(id);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                ReplaceAtomically(tempPath, path);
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

            return id;
        }

        public static string GenerateRandomHex(int byteLength)
        {
            var bytes = new byte[byteLength];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            return ToLowerHex(bytes);
        }

        public static bool IsLowerHex(string value, int expectedLength)
        {
            if (value == null || value.Length != expectedLength)
            {
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool digit = c >= '0' && c <= '9';
                bool lower = c >= 'a' && c <= 'f';
                if (!digit && !lower)
                {
                    return false;
                }
            }

            return true;
        }

        public static string ToLowerHex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return string.Empty;
            }

            const string hex = "0123456789abcdef";
            var chars = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                chars[i * 2] = hex[b >> 4];
                chars[(i * 2) + 1] = hex[b & 0x0F];
            }

            return new string(chars);
        }

        internal static void ReplaceAtomically(string sourcePath, string destinationPath)
        {
            if (File.Exists(destinationPath))
            {
                try
                {
                    File.Replace(sourcePath, destinationPath, null);
                    return;
                }
                catch (PlatformNotSupportedException)
                {
                }
                catch (IOException)
                {
                }

                File.Delete(destinationPath);
            }

            File.Move(sourcePath, destinationPath);
        }
    }
}
