using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    internal sealed class FabricInstaller : ILoaderInstaller
    {
        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            JNode array = await FetchListAsync(context).ConfigureAwait(false);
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

        public async Task<List<LoaderVersionInfo>> ListVersionDetailsAsync(LoaderInstallContext context)
        {
            JNode array = await FetchListAsync(context).ConfigureAwait(false);
            var result = new List<LoaderVersionInfo>();
            for (int i = 0; i < array.Count; i++)
            {
                string version = JsonFields.String(JsonFields.Nav(array.Get(i), "loader"), "version");
                if (version != null)
                {
                    result.Add(new LoaderVersionInfo
                    {
                        Version = version,
                        Label = version,
                        IsStable = JsonFields.Bool(array.Get(i), "stable", true),
                    });
                }
            }

            return result;
        }

        private static async Task<JNode> FetchListAsync(LoaderInstallContext context)
        {
            string path = "v2/versions/loader/" + Uri.EscapeDataString(context.McVersion);
            JNode array = await context.GetJsonFirstWorkingAsync(MetaUrls(path, context), IsValidList).ConfigureAwait(false);
            if (array.Type != JNodeType.Array)
            {
                throw new FormatException(L.Loaders.ListFailed);
            }

            return array;
        }

        private static bool IsValidList(JNode node)
        {
            return node != null && node.Type == JNodeType.Array;
        }

        private static bool IsValidProfile(JNode node)
        {
            return node != null
                && node.Type == JNodeType.Object
                && !string.IsNullOrWhiteSpace(JsonFields.String(node, "mainClass"))
                && !string.IsNullOrWhiteSpace(JsonFields.String(node, "id"));
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            GameRepo.ValidateVersionId(context.McVersion);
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

            GameRepo.ValidateVersionId(loaderVersion);
            context.ResolvedLoaderVersion = loaderVersion;
            context.NewVersionId = context.McVersion + "-fabric-" + loaderVersion;
            GameRepo.ValidateVersionId(context.NewVersionId);

            string path = "v2/versions/loader/"
                + Uri.EscapeDataString(context.McVersion) + "/"
                + Uri.EscapeDataString(loaderVersion) + "/profile/json";
            JNode profile = await context.GetJsonFirstWorkingAsync(MetaUrls(path, context), IsValidProfile).ConfigureAwait(false);
            if (!IsValidProfile(profile))
            {
                throw new FormatException(L.Loaders.ProfileMissing);
            }

            await context.WriteVersionJsonAsync(profile).ConfigureAwait(false);
        }

        private static IList<string> MetaUrls(string path, LoaderInstallContext context)
        {
            var urls = new List<string>();
            string official = "https://meta.fabricmc.net/" + path;
            string mirror = "https://bmclapi2.bangbang93.com/fabric-meta/" + path;
            string mode = context.Settings == null
                ? MirrorRules.ModeMirrorFirst
                : context.Settings.GetString("download.gameSource", MirrorRules.ModeMirrorFirst);
            bool officialOnly = string.Equals(mode, MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
            bool officialFirst = string.Equals(mode, MirrorRules.ModeOfficialFirst, StringComparison.OrdinalIgnoreCase);
            bool mirrorEnabled = !officialOnly && MirrorSet.IsMirrorEnabled(mirror, context.Settings);
            if (officialFirst)
            {
                urls.Add(official);
            }

            if (mirrorEnabled)
            {
                urls.Add(mirror);
            }

            if (!officialFirst)
            {
                urls.Add(official);
            }

            return urls;
        }
    }
}
