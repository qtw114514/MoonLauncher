using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Content
{
    public static class LocalContent
    {
        private const string DisabledSuffix = ".disabled";

        // jar 与 zip（含 .disabled 变体）；坏文件不抛出，只是回退文件名并记 LoadError
        public static List<LocalModItem> Scan(string dir)
        {
            var list = new List<LocalModItem>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return list;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(dir);
            }
            catch (Exception ex)
            {
                Log.Warn("scan content dir failed: " + ex.Message);
                return list;
            }

            foreach (string file in files)
            {
                string logical = file.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                    ? file.Substring(0, file.Length - DisabledSuffix.Length)
                    : file;
                if (logical.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
                    || logical.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(ReadFile(file));
                }
            }

            list.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        public static LocalModItem ReadFile(string path)
        {
            var item = new LocalModItem { FilePath = path, Enabled = !path.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase) };
            try
            {
                item.Size = new FileInfo(path).Length;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    ModJarMeta.Read(zip, item);
                    if (item.Icon == null)
                    {
                        item.Icon = ModJarMeta.ReadFallbackIcon(zip);
                    }
                }
            }
            catch (Exception ex)
            {
                item.LoadError = ex.Message;
            }

            if (string.IsNullOrWhiteSpace(item.DisplayName))
            {
                string name = item.FileName;
                if (name.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    name = name.Substring(0, name.Length - DisabledSuffix.Length);
                }

                item.DisplayName = Path.GetFileNameWithoutExtension(name);
            }

            return item;
        }

        // xxx.jar ↔ xxx.jar.disabled；返回改名后的路径
        public static string SetEnabled(LocalModItem item, bool enabled)
        {
            if (item == null)
            {
                throw new ArgumentNullException("item");
            }

            if (item.Enabled == enabled)
            {
                return item.FilePath;
            }

            string target = enabled
                ? item.FilePath.Substring(0, item.FilePath.Length - DisabledSuffix.Length)
                : item.FilePath + DisabledSuffix;
            if (File.Exists(target))
            {
                throw new IOException(string.Format(L.Content.Mod.Duplicate, Path.GetFileName(target)));
            }

            File.Move(item.FilePath, target);
            item.FilePath = target;
            item.Enabled = enabled;
            return target;
        }

        // 回收站是 Windows Shell API，netstandard2.0 跨平台没有可用替代，直接删除
        public static void Delete(LocalModItem item)
        {
            if (item == null)
            {
                return;
            }

            try
            {
                if (File.Exists(item.FilePath))
                {
                    File.Delete(item.FilePath);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("delete content file failed: " + ex.Message);
                throw;
            }
        }
    }
}
