namespace MoonLauncher.ViewModels.Multiplayer
{
    public sealed class ScaffoldingManifestItem
    {
        internal ScaffoldingManifestItem(
            string playerName,
            string machineId,
            string userId,
            string fileName,
            string sha256,
            string receivedAtText,
            string savedFile)
        {
            PlayerName = playerName ?? string.Empty;
            MachineId = machineId ?? string.Empty;
            UserId = userId ?? string.Empty;
            FileName = fileName ?? string.Empty;
            Sha256 = sha256 ?? string.Empty;
            ReceivedAtText = receivedAtText ?? string.Empty;
            SavedFile = savedFile ?? string.Empty;
        }

        public string PlayerName { get; private set; }

        public string MachineId { get; private set; }

        public string UserId { get; private set; }

        public string FileName { get; private set; }

        public string Sha256 { get; private set; }

        public string ReceivedAtText { get; private set; }

        public string SavedFile { get; private set; }
    }
}
