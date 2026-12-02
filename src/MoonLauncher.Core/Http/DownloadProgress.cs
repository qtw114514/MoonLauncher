namespace MoonLauncher.Core.Http
{
    public sealed class DownloadProgress
    {
        public long ReceivedBytes { get; set; }

        // 未知大小的文件按估算值计入
        public long TotalBytes { get; set; }

        public double SpeedBytesPerSecond { get; set; }

        public string SourceName { get; set; }
    }
}
