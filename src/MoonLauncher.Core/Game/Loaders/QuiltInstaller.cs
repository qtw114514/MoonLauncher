using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    internal sealed class QuiltInstaller : ILoaderInstaller
    {
        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            return await FetchVersionsAsync(context).ConfigureAwait(false);
        }

        public async Task<List<LoaderVersionInfo>> ListVersionDetailsAsync(LoaderInstallContext context)
        {
            List<string> versions = await FetchVersionsAsync(context).ConfigureAwait(false);
            var result = new List<LoaderVersionInfo>(versions.Count);
            for (int i = 0; i < versions.Count; i++)
            {
                result.Add(new LoaderVersionInfo
                {
                    Version = versions[i],
                    Label = versions[i],
                    IsStable = versions[i].IndexOf("-beta", StringComparison.OrdinalIgnoreCase) < 0,
                });
            }

            return result;
        }

        private static async Task<List<string>> FetchVersionsAsync(LoaderInstallContext context)
        {
            string path = "v3/versions/loader/" + Uri.EscapeDataString(context.McVersion);
            var netHttp = context.Http as NetHttpClient;
            try
            {
                return await SourceRacer.RaceAsync(
                    MetaUrls(path, context),
                    async (url, ct) =>
                    {
                        string text = netHttp != null
                            ? await netHttp.GetStringOnceAsync(url, ct).ConfigureAwait(false)
                            : await context.Http.GetStringAsync(url, ct).ConfigureAwait(false);
                        JNode root = JNode.Parse(text);
                        var result = new List<string>();
                        CollectLoaderVersions(root, result);
                        if (result.Count == 0)
                        {
                            throw new FormatException(L.Loaders.ListFailed);
                        }

                        return result;
                    },
                    context.CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new System.IO.IOException(L.Http.AllSourcesFailed, ex);
            }
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            GameRepo.ValidateVersionId(context.McVersion);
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

            GameRepo.ValidateVersionId(loaderVersion);
            context.ResolvedLoaderVersion = loaderVersion;
            context.NewVersionId = context.McVersion + "-quilt-" + loaderVersion;
            GameRepo.ValidateVersionId(context.NewVersionId);

            string path = "v3/versions/loader/"
                + Uri.EscapeDataString(context.McVersion) + "/"
                + Uri.EscapeDataString(loaderVersion) + "/profile/json";
            JNode profile = await context.GetJsonFirstWorkingAsync(MetaUrls(path, context), IsValidProfile).ConfigureAwait(false);
            await context.WriteVersionJsonAsync(profile).ConfigureAwait(false);
        }

        private static bool IsValidProfile(JNode profile)
        {
            return profile != null
                && profile.Type == JNodeType.Object
                && !string.IsNullOrWhiteSpace(JsonFields.String(profile, "id"))
                && !string.IsNullOrWhiteSpace(JsonFields.String(profile, "inheritsFrom"));
        }

        private static IList<string> MetaUrls(string path, LoaderInstallContext context)
        {
            var urls = new List<string>();
            string official = "https://meta.quiltmc.org/" + path;
            string mirror = "https://bmclapi2.bangbang93.com/quilt-meta/" + path;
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

        private static void CollectLoaderVersions(JNode root, List<string> output)
        {
            if (root == null)
            {
                return;
            }

            if (root.Type == JNodeType.Array)
            {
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
