using System;
using System.IO;
using MoonLauncher.Core.Logging;
using Xunit;

namespace MoonLauncher.Tests.Logging
{
    public class LogFileTests : IDisposable
    {
        private readonly string _dir;

        public LogFileTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-log-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            Log.CloseFile();
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void UseFileWritesEntriesToDisk()
        {
            string path = Path.Combine(_dir, "logs", "launcher.log");
            string marker = "marker-" + Guid.NewGuid().ToString("N");

            Log.UseFile(path);
            Log.Info(marker);

            bool found = false;
            for (int i = 0; i < 40 && !found; i++)
            {
                found = File.Exists(path) && ReadLog(path).Contains(marker);
                if (!found)
                {
                    System.Threading.Thread.Sleep(100);
                }
            }

            Assert.True(found, "log entry did not reach the file");
        }

        // 日志句柄以写共享持有文件，读取方需放开写共享
        private static string ReadLog(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(file))
            {
                return reader.ReadToEnd();
            }
        }

        [Fact]
        public void MemoryBufferAndRecentEntriesStillWork()
        {
            string marker = "buffer-" + Guid.NewGuid().ToString("N");

            Log.Warn(marker);

            Assert.Contains(Log.RecentEntries(), line => line.Contains(marker));
        }
    }
}
