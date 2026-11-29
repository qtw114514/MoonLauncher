using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Game.Loaders
{
    // 版本来源：https://files.minecraftforge.net/maven/net/minecraftforge/forge/maven-metadata.json
    internal sealed class ForgeInstaller : InstallerJarLoader
    {
        protected override string IdPrefix
        {
            get { return "forge"; }
        }

        protected override string OfficialMavenBase
        {
            get { return "https://maven.minecraftforge.net/"; }
        }

        // 分键 json 只在 files.minecraftforge.net/maven 下；maven.minecraftforge.net（Reposilite）返回 404
        protected override string OfficialMetadataBase
        {
            get { return "https://files.minecraftforge.net/maven/"; }
        }

        protected override string MetadataRelativePath(string mcVersion)
        {
            return "net/minecraftforge/forge/maven-metadata.json";
        }

        protected override bool MatchesMcVersion(string mcVersion, string mavenVersion)
        {
            // 老版本带后缀（1.7.10-10.13.4.1614-1.7.10），统一按 "mc-" 前缀过滤
            return mavenVersion.StartsWith(mcVersion + "-", StringComparison.Ordinal);
        }

        protected override string FullVersion(string mcVersion, string bareVersion)
        {
            return mcVersion + "-" + bareVersion;
        }

        protected override string BareVersion(string mcVersion, string mavenVersion)
        {
            return mavenVersion.Substring(mcVersion.Length + 1);
        }

        protected override string InstallerJarPath(string fullVersion)
        {
            return "net/minecraftforge/forge/" + fullVersion + "/forge-" + fullVersion + "-installer.jar";
        }
    }
}
