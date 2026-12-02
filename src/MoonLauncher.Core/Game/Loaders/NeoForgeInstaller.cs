using System;
using System.Collections.Generic;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Game.Loaders
{
    // 版本来源：https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml
    // 官方只发标准 maven-metadata.xml，没有 json；1.20.1 的构件挂在 net.neoforged:forge 下
    internal sealed class NeoForgeInstaller : InstallerJarLoader
    {
        protected override string IdPrefix
        {
            get { return "neoforge"; }
        }

        protected override string OfficialMavenBase
        {
            get { return "https://maven.neoforged.net/releases/"; }
        }

        protected override string MetadataRelativePath(string mcVersion)
        {
            // 1.20.1 的构件挂在 net.neoforged:forge 下
            return mcVersion == "1.20.1"
                ? "net/neoforged/forge/maven-metadata.xml"
                : "net/neoforged/neoforge/maven-metadata.xml";
        }

        // BMCLAPI 专用 API：按 MC 过滤、比全量 xml 快；上游会 500，失败自动回退 maven 候选
        protected override IList<LoaderMetadataSource> ExtraMetadataSources(LoaderInstallContext context)
        {
            var sources = new List<LoaderMetadataSource>();
            string url = "https://bmclapi2.bangbang93.com/neoforge/list/" + Uri.EscapeDataString(context.McVersion);
            string mode = context.Settings == null
                ? MirrorRules.ModeMirrorFirst
                : context.Settings.GetString("download.gameSource", MirrorRules.ModeMirrorFirst);
            if (!string.Equals(mode, MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase)
                && MirrorSet.IsMirrorEnabled(url, context.Settings))
            {
                sources.Add(new LoaderMetadataSource(url, true));
            }

            return sources;
        }

        // 高校 BMCLAPI 镜像站，标准 maven 布局（根下直接挂 group 路径，无 /maven 段）；
        // BMCLAPI 对 net/neoforged/** 不提供哈希副车，多两个独立 host 才能走共识校验
        protected override IList<string> ExtraMavenRoots
        {
            get
            {
                return new List<string>
                {
                    "https://mirrors.lzu.edu.cn/bmclapi/",
                    "https://mirrors.qlu.edu.cn/bmclapi/",
                };
            }
        }

        protected override bool MatchesMcVersion(string mcVersion, string mavenVersion)
        {
            if (mcVersion == "1.20.1")
            {
                // 1.20.1 的 NeoForge 沿用了旧 artifact，maven 版本号带 MC 前缀；
                // BMCLAPI list API 混有裸号条目（47.1.x，本身不含 MC 前缀），同样属于 1.20.1
                return mavenVersion.StartsWith("1.20.1-", StringComparison.Ordinal)
                    || mavenVersion.StartsWith("47.1.", StringComparison.Ordinal);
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
