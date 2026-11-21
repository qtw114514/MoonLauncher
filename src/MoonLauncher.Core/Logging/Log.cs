using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace MoonLauncher.Core.Logging
{
    public static class Log
    {
        public const string LevelDebug = "DEBUG";
        public const string LevelInfo = "INFO";
        public const string LevelWarn = "WARN";
        public const string LevelError = "ERROR";

        private const int BufferCapacity = 200;
        private static readonly LinkedList<string> Buffer = new LinkedList<string>();
        private static StreamWriter _fileWriter;

        public static event Action<string> Written;

        // 由具体服务调用；静态构造里开文件会让设计期/测试进程无辜持有句柄
        public static void UseFile(string path)
        {
            lock (Buffer)
            {
                CloseFileLocked();
                try
                {
                    string directory = Path.GetDirectoryName(Path.GetFullPath(path));
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    _fileWriter = new StreamWriter(path, true);
                    _fileWriter.AutoFlush = true;
                }
                catch (Exception ex)
                {
                    _fileWriter = null;
                    System.Diagnostics.Debug.WriteLine("Log.UseFile failed: " + ex.Message);
                }
            }
        }

        public static void CloseFile()
        {
            lock (Buffer)
            {
                CloseFileLocked();
            }
        }

        public static void Debug(string message)
        {
            Write(LevelDebug, message);
        }

        public static void Info(string message)
        {
            Write(LevelInfo, message);
        }

        public static void Warn(string message)
        {
            Write(LevelWarn, message);
        }

        public static void Error(string message)
        {
            Write(LevelError, message);
        }

        public static IList<string> RecentEntries()
        {
            lock (Buffer)
            {
                return new List<string>(Buffer);
            }
        }

        private static void Write(string level, string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " [" + level + "] " + message;
            lock (Buffer)
            {
                Buffer.AddLast(line);
                while (Buffer.Count > BufferCapacity)
                {
                    Buffer.RemoveFirst();
                }

                if (_fileWriter != null)
                {
                    try
                    {
                        _fileWriter.WriteLine(line);
                    }
                    catch (Exception ex)
                    {
                        _fileWriter = null;
                        System.Diagnostics.Debug.WriteLine("Log file write failed: " + ex.Message);
                    }
                }
            }

            System.Diagnostics.Debug.WriteLine(line);
            var handler = Written;
            if (handler != null)
            {
                handler(line);
            }
        }

        private static void CloseFileLocked()
        {
            if (_fileWriter == null)
            {
                return;
            }

            try
            {
                _fileWriter.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Log file close failed: " + ex.Message);
            }

            _fileWriter = null;
        }
    }
}
