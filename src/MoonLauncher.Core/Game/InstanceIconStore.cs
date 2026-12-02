using System;
using System.IO;

namespace MoonLauncher.Core.Game
{
    // 实例自定义图标：固定存 versions/<id>/icon.png（PCL2/HMCL 同款约定，实例迁移时图标跟着走）。
    // jpg 直接以 .png 文件名存放，解码器认文件头不认扩展名
    public sealed class InstanceIconStore
    {
        public const string IconFileName = "icon.png";

        private readonly GameRepo _repo;

        public InstanceIconStore(GameRepo repo)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            _repo = repo;
        }

        public string GetIconPath(string versionId)
        {
            string path = IconPath(versionId);
            return File.Exists(path) ? path : null;
        }

        // 没有自定义图标时返回 null；读取失败按没有处理，不拖垮列表
        public byte[] ReadIcon(string versionId)
        {
            string path = GetIconPath(versionId);
            if (path == null)
            {
                return null;
            }

            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // 扩展名或文件头不是 png/jpg 时抛 InvalidDataException
        public byte[] ReadSource(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                throw new FileNotFoundException("icon source not found", sourcePath);
            }

            string extension = Path.GetExtension(sourcePath) ?? string.Empty;
            bool knownExtension = string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase);
            if (!knownExtension)
            {
                throw new InvalidDataException("not a png or jpeg image");
            }

            byte[] source = File.ReadAllBytes(sourcePath);
            if (!HasImageSignature(source))
            {
                throw new InvalidDataException("not a png or jpeg image");
            }

            return source;
        }

        public void SetIcon(string versionId, string sourcePath)
        {
            ReadSource(sourcePath);
            string path = IconPath(versionId);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(sourcePath, path, true);
        }

        public void SetIcon(string versionId, byte[] png)
        {
            if (!HasPngSignature(png))
            {
                throw new InvalidDataException("not a png image");
            }

            string path = IconPath(versionId);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, png);
        }

        public void ResetIcon(string versionId)
        {
            string path = IconPath(versionId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private string IconPath(string versionId)
        {
            // versionId 直接拼进路径，挡掉目录穿越
            if (string.IsNullOrEmpty(versionId) || Path.GetFileName(versionId) != versionId)
            {
                throw new ArgumentException("Invalid version id", "versionId");
            }

            return Path.Combine(_repo.VersionDir(versionId), IconFileName);
        }

        private static bool HasImageSignature(byte[] source)
        {
            return HasPngSignature(source)
                || source != null && source.Length >= 3
                && source[0] == 0xFF && source[1] == 0xD8 && source[2] == 0xFF;
        }

        private static bool HasPngSignature(byte[] source)
        {
            return source != null && source.Length >= 4
                && source[0] == 0x89 && source[1] == 0x50
                && source[2] == 0x4E && source[3] == 0x47;
        }
    }
}
