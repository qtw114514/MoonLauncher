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
        public const string LiteLoader = "Icon.Loader.LiteLoader";
        public const string VanillaAsset = "grass.png";
        public const string CraftingAsset = "crafting.png";
        public const string ForgeAsset = "forge.png";
        public const string NeoForgeAsset = "neoforge.png";
        public const string FabricAsset = "fabric.png";
        public const string QuiltAsset = "quilt.png";
        public const string OptiFineAsset = "optifine.png";
        public const string FallbackAsset = "furnace.png";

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
                case VersionLoader.LiteLoader:
                    return LiteLoader;
                default:
                    return Vanilla;
            }
        }

        public static string AssetFor(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Vanilla:
                    return VanillaAsset;
                case VersionLoader.Forge:
                    return ForgeAsset;
                case VersionLoader.NeoForge:
                    return NeoForgeAsset;
                case VersionLoader.Fabric:
                    return FabricAsset;
                case VersionLoader.Quilt:
                    return QuiltAsset;
                case VersionLoader.OptiFine:
                    return OptiFineAsset;
                default:
                    return FallbackAsset;
            }
        }
    }
}
