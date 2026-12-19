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
        private const long MaxLogFileBytes = 5L * 1024L * 1024L;
        private static readonly LinkedList<string> Buffer = new LinkedList<string>();
        private static StreamWriter _fileWriter;
        private static string _filePath;
        private static long _writtenBytes;

        public static event Action<string> Written;

        public static void UseFile(string path)
        {
            lock (Buffer)
            {
                CloseFileLocked();
                try
                {
                    string fullPath = Path.GetFullPath(path);
                    string directory = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    RotateIfOversizedLocked(fullPath);
                    _filePath = fullPath;
                    _writtenBytes = File.Exists(fullPath) ? new FileInfo(fullPath).Length : 0;
                    _fileWriter = new StreamWriter(fullPath, true);
                    _fileWriter.AutoFlush = true;
                }
                catch (Exception ex)
                {
                    _fileWriter = null;
                    _filePath = null;
                    _writtenBytes = 0;
                    System.Diagnostics.Debug.WriteLine("Log.UseFile failed: " + ex.Message);
                }
            }
        }

        private static void RotateIfOversizedLocked(string fullPath)
        {
            if (!File.Exists(fullPath))
            {
                return;
            }

            if (new FileInfo(fullPath).Length < MaxLogFileBytes)
            {
                return;
            }

            string archivePath = fullPath + ".1";
            if (File.Exists(archivePath))
            {
                File.Delete(archivePath);
            }

            File.Move(fullPath, archivePath);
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
                        _writtenBytes += System.Text.Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
                        if (_writtenBytes >= MaxLogFileBytes && _filePath != null)
                        {
                            string currentPath = _filePath;
                            CloseFileLocked();
                            RotateIfOversizedLocked(currentPath);
                            _filePath = currentPath;
                            _writtenBytes = 0;
                            _fileWriter = new StreamWriter(currentPath, true);
                            _fileWriter.AutoFlush = true;
                        }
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
            _filePath = null;
            _writtenBytes = 0;
        }
    }
}
