using MoonLauncher.Core.Game;

namespace MoonLauncher.ViewModels.Game
{
    // 首页版本行：InstalledVersion 加自定义图标字节；没有图标时 UI 回退到加载器字母块
    // Parent 供右键菜单直接绑定命令与文案（popup 视觉树里 PlacementTarget/Tag 链不可靠）
    public sealed class HomeVersionItem : ViewModelBase
    {
        private bool _isCurrent;

        public HomeVersionItem(HomeViewModel parent, InstalledVersion version, byte[] icon)
        {
            Parent = parent;
            Version = version;
            Icon = icon;
        }

        public HomeViewModel Parent { get; private set; }
        public InstalledVersion Version { get; private set; }
        public byte[] Icon { get; private set; }

        public bool HasIcon { get { return Icon != null && Icon.Length > 0; } }
        public string IconKey { get { return LoaderIcons.KeyFor(Loader); } }
        public string IconAsset { get { return Loader != VersionLoader.Vanilla ? LoaderIcons.AssetFor(Loader) : GameVersionIcons.AssetForInstalled(Version, null); } }
        public bool HasDefaultIcon { get { return !HasIcon && IconAsset != null; } }
        public bool HasVectorIcon { get { return !HasIcon && IconAsset == null; } }
        public bool IsCurrent { get { return _isCurrent; } }

        public string Id { get { return Version.Id; } }
        public VersionLoader Loader { get { return Version.Loader; } }
        public string Type { get { return Version.Type; } }
        public bool IsComplete { get { return Version.IsComplete; } }

        public void SetCurrent(bool value)
        {
            if (_isCurrent == value)
            {
                return;
            }

            _isCurrent = value;
            RaisePropertyChanged("IsCurrent");
        }
    }
}
