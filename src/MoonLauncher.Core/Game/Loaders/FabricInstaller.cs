using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    // 版本来源：https://meta.fabricmc.net/v2/versions/loader/<mc>（返回数组，从新到旧）
    internal sealed class FabricInstaller : ILoaderInstaller
    {
        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            string url = "https://meta.fabricmc.net/v2/versions/loader/" + Uri.EscapeDataString(context.McVersion);
            JNode array = await context.GetJsonFirstWorkingAsync(new List<string> { url }).ConfigureAwait(false);
            if (array.Type != JNodeType.Array)
            {
                throw new FormatException(L.Loaders.ListFailed);
            }

            var result = new List<string>();
            for (int i = 0; i < array.Count; i++)
            {
                string version = JsonFields.String(JsonFields.Nav(array.Get(i), "loader"), "version");
                if (version != null)
                {
                    result.Add(version);
                }
            }

            return result;
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            List<string> versions = await ListVersionsAsync(context).ConfigureAwait(false);
            if (versions.Count == 0)
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (fabric " + context.McVersion + ")");
            }

            string loaderVersion = context.LoaderVersion ?? versions[0];
            if (!versions.Contains(loaderVersion))
            {
                throw new InvalidOperationException(L.Loaders.VersionNotFound + " (" + loaderVersion + ")");
            }

            context.NewVersionId = context.McVersion + "-fabric-" + loaderVersion;

            // meta 直接给合成好的 version json
            string profileUrl = "https://meta.fabricmc.net/v2/versions/loader/"
                + Uri.EscapeDataString(context.McVersion) + "/"
                + Uri.EscapeDataString(loaderVersion) + "/profile/json";
            JNode profile = await context.GetJsonFirstWorkingAsync(new List<string> { profileUrl }).ConfigureAwait(false);
            if (profile.Type != JNodeType.Object)
            {
                throw new FormatException(L.Loaders.ProfileMissing);
            }

            await context.WriteVersionJsonAsync(profile).ConfigureAwait(false);
        }
    }
}
