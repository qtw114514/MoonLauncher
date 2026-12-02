namespace MoonLauncher.Core.Content
{
    public sealed class ContentDownloadProgress
    {
        public double Ratio { get; set; }

        public double SpeedBytesPerSecond { get; set; }

        public long ReceivedBytes { get; set; } = -1;

        public long TotalBytes { get; set; } = -1;

        public string SourceName { get; set; }
    }
}
