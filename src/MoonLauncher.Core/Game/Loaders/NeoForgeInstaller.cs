using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Game.Loaders
{
    // 版本来源：https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.json
    internal sealed class NeoForgeInstaller : InstallerJarLoader
    {
        private const string MetadataRelativePath = "net/neoforged/neoforge/maven-metadata.json";

        protected override string IdPrefix
        {
            get { return "neoforge"; }
        }

        protected override string OfficialMavenBase
        {
            get { return "https://maven.neoforged.net/releases/"; }
        }

        protected override IList<string> MetadataUrls
        {
            get
            {
                return new List<string>
                {
                    "https://bmclapi2.bangbang93.com/maven/" + MetadataRelativePath,
                    "https://maven.neoforged.net/releases/" + MetadataRelativePath,
                };
            }
        }

        protected override bool MatchesMcVersion(string mcVersion, string mavenVersion)
        {
            if (mcVersion == "1.20.1")
            {
                // 1.20.1 的 NeoForge 沿用了旧 artifact，版本号带 MC 前缀
                return mavenVersion.StartsWith("1.20.1-", StringComparison.Ordinal);
            }

            // 之后版本号前两位对应 MC 次版本：21.1.x ↔ 1.21.1，20.6.x ↔ 1.20.6
            string[] parts = mcVersion.Split('.');
            if (parts.Length < 2)
            {
                return false;
            }

            string minor = parts.Length > 2 ? parts[2] : "0";
            return mavenVersion.StartsWith(parts[1] + "." + minor + ".", StringComparison.Ordinal);
        }

        protected override string FullVersion(string mcVersion, string bareVersion)
        {
            return mcVersion == "1.20.1" && !bareVersion.StartsWith("1.20.1-", StringComparison.Ordinal)
                ? "1.20.1-" + bareVersion
                : bareVersion;
        }

        protected override string BareVersion(string mcVersion, string mavenVersion)
        {
            // 1.20.1 的 maven 版本号带 MC 前缀，UI 与版本 id 用裸号
            return mavenVersion.StartsWith("1.20.1-", StringComparison.Ordinal)
                ? mavenVersion.Substring("1.20.1-".Length)
                : mavenVersion;
        }

        protected override string InstallerJarPath(string fullVersion)
        {
            // 1.20.1 的构件挂在 net.neoforged:forge 下
            return fullVersion.StartsWith("1.20.1-", StringComparison.Ordinal)
                ? "net/neoforged/forge/" + fullVersion + "/forge-" + fullVersion + "-installer.jar"
                : "net/neoforged/neoforge/" + fullVersion + "/neoforge-" + fullVersion + "-installer.jar";
        }
    }
}
