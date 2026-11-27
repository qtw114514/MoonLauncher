using MoonLauncher.Core.Game;

namespace MoonLauncher.ViewModels.Game
{
    // 加载器图标资源键；UI 按 key 解析几何，缺 key 时回退 Icon.Cube
    public static class LoaderIcons
    {
        public const string Vanilla = "Icon.Loader.Vanilla";
        public const string Forge = "Icon.Loader.Forge";
        public const string NeoForge = "Icon.Loader.NeoForge";
        public const string Fabric = "Icon.Loader.Fabric";
        public const string Quilt = "Icon.Loader.Quilt";
        public const string OptiFine = "Icon.Loader.OptiFine";

        public static string KeyFor(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge:
                    return Forge;
                case VersionLoader.NeoForge:
                    return NeoForge;
                case VersionLoader.Fabric:
                    return Fabric;
                case VersionLoader.Quilt:
                    return Quilt;
                case VersionLoader.OptiFine:
                    return OptiFine;
                default:
                    return Vanilla;
            }
        }
    }
}
