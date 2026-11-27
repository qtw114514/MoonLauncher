using MoonLauncher.Core.Game;

namespace MoonLauncher.ViewModels.Game
{
    // 首页版本行：InstalledVersion 加自定义图标字节；没有图标时 UI 回退到加载器字母块
    public sealed class HomeVersionItem
    {
        public HomeVersionItem(InstalledVersion version, byte[] icon)
        {
            Version = version;
            Icon = icon;
        }

        public InstalledVersion Version { get; private set; }
        public byte[] Icon { get; private set; }

        public bool HasIcon { get { return Icon != null && Icon.Length > 0; } }

        public string Id { get { return Version.Id; } }
        public VersionLoader Loader { get { return Version.Loader; } }
        public string Type { get { return Version.Type; } }
        public bool IsComplete { get { return Version.IsComplete; } }
    }
}
