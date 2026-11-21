using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    // 版本来源：https://v1.quiltmc.org/api/loader/<mc>；接口无公开文档，响应形状按 fabric-meta 同款解析，object 形态是旧版包装的兜底
    internal sealed class QuiltInstaller : ILoaderInstaller
    {
        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            string url = "https://v1.quiltmc.org/api/loader/" + Uri.EscapeDataString(context.McVersion);
            JNode root = await context.GetJsonFirstWorkingAsync(new List<string> { url }).ConfigureAwait(false);
            var result = new List<string>();
            CollectLoaderVersions(root, result);
            return result;
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            List<string> versions = await ListVersionsAsync(context).ConfigureAwait(false);
            if (versions.Count == 0)
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (quilt " + context.McVersion + ")");
            }

            string loaderVersion = context.LoaderVersion ?? versions[0];
            if (!versions.Contains(loaderVersion))
            {
                throw new InvalidOperationException(L.Loaders.VersionNotFound + " (" + loaderVersion + ")");
            }

            context.NewVersionId = context.McVersion + "-quilt-" + loaderVersion;

            string profileUrl = "https://v1.quiltmc.org/api/loader/"
                + Uri.EscapeDataString(context.McVersion) + "/"
                + Uri.EscapeDataString(loaderVersion) + "/profile/json";
            JNode profile = await context.GetJsonFirstWorkingAsync(new List<string> { profileUrl }).ConfigureAwait(false);
            if (profile.Type != JNodeType.Object)
            {
                throw new FormatException(L.Loaders.ProfileMissing);
            }

            await context.WriteVersionJsonAsync(profile).ConfigureAwait(false);
        }

        private static void CollectLoaderVersions(JNode root, List<string> output)
        {
            if (root == null)
            {
                return;
            }

            if (root.Type == JNodeType.Array)
            {
                // 数组形态：与 fabric-meta 相同，每项 { loader: { version } }
                for (int i = 0; i < root.Count; i++)
                {
                    string version = JsonFields.String(JsonFields.Nav(root.Get(i), "loader"), "version");
                    if (version != null)
                    {
                        output.Add(version);
                    }
                }

                return;
            }

            if (root.Type == JNodeType.Object)
            {
                // 兜底形态：{ loaders: [ { version } 或 { loader: { version } } ] }
                JNode loaders = JsonFields.Nav(root, "loaders");
                if (loaders == null || loaders.Type != JNodeType.Array)
                {
                    return;
                }

                for (int i = 0; i < loaders.Count; i++)
                {
                    JNode item = loaders.Get(i);
                    string version = JsonFields.String(item, "version")
                        ?? JsonFields.String(JsonFields.Nav(item, "loader"), "version");
                    if (version != null)
                    {
                        output.Add(version);
                    }
                }
            }
        }
    }
}
