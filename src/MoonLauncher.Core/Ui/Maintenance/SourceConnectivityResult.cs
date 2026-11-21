namespace MoonLauncher.Core.Ui.Maintenance
{
    public sealed class SourceConnectivityResult
    {
        public string SourceName { get; set; }

        public string Url { get; set; }

        public bool IsReachable { get; set; }

        public long LatencyMilliseconds { get; set; }

        public string Error { get; set; }
    }
}
