using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    internal sealed class LiteLoaderInstaller : ILoaderInstaller
    {
        private const string TweakClass = "com.mumfrey.liteloader.launch.LiteLoaderTweaker";
        private const string BmclapiListUrl = "https://bmclapi2.bangbang93.com/liteloader/list";
        private const string BmclapiDownloadBase = "https://bmclapi2.bangbang93.com/liteloader/download?version=";

        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            List<LiteLoaderEntry> entries = await FetchEntriesAsync(context).ConfigureAwait(false);
            var result = new List<string>(entries.Count);
            foreach (LiteLoaderEntry entry in entries)
            {
                result.Add(entry.Version);
            }

            return result;
        }

        public async Task<List<LoaderVersionInfo>> ListVersionDetailsAsync(LoaderInstallContext context)
        {
            List<LiteLoaderEntry> entries = await FetchEntriesAsync(context).ConfigureAwait(false);
            var result = new List<LoaderVersionInfo>(entries.Count);
            foreach (LiteLoaderEntry entry in entries)
            {
                result.Add(new LoaderVersionInfo
                {
                    Version = entry.Version,
                    Label = entry.BuildLabel,
                    IsStable = entry.IsRelease,
                });
            }

            return result;
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            List<LiteLoaderEntry> entries = await FetchEntriesAsync(context).ConfigureAwait(false);
            if (entries.Count == 0)
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (LiteLoader " + context.McVersion + ")");
            }

            LiteLoaderEntry selected = entries[0];
            if (!string.IsNullOrEmpty(context.LoaderVersion))
            {
                selected = entries.Find(e => string.Equals(e.Version, context.LoaderVersion, StringComparison.OrdinalIgnoreCase));
                if (selected == null)
                {
                    throw new InvalidOperationException(L.Loaders.VersionNotFound + " (" + context.LoaderVersion + ")");
                }
            }

            bool onLoader = !string.IsNullOrEmpty(context.BaseVersionId)
                && !string.Equals(context.BaseVersionId, context.McVersion, StringComparison.OrdinalIgnoreCase);
            string baseVersionId = onLoader ? context.BaseVersionId : context.McVersion;
            GameRepo.ValidateVersionId(context.McVersion);
            GameRepo.ValidateVersionId(baseVersionId);
            GameRepo.ValidateVersionId(selected.Version);
            context.NewVersionId = baseVersionId + "-liteloader-" + selected.Version;
            GameRepo.ValidateVersionId(context.NewVersionId);
            context.ResolvedLoaderVersion = selected.Version;

            string libraryName = "com.mumfrey:liteloader:" + selected.Version;
            string localPath = RemoteFile.CombineLibrariesPath(context.Repo.LibrariesDir, MavenName.Parse(libraryName).RelativePath);
            context.Report(L.Loaders.StageInstaller, 0.3);
            await context.DownloadFileAsync(RemoteFile.Create(
                localPath,
                null,
                -1,
                new List<string> { BmclapiDownloadBase + Uri.EscapeDataString(selected.Version) })).ConfigureAwait(false);
            if (!File.Exists(localPath) || new FileInfo(localPath).Length == 0)
            {
                throw new IOException(L.Game.ProcessorOutputInvalid + " (" + selected.Version + ")");
            }

            JNode baseJson = JNode.Parse(File.ReadAllText(context.Repo.VersionJsonPath(baseVersionId)));
            var json = JNode.CreateObject();
            json["type"] = JNode.CreateString("release");
            string mainClass = onLoader ? JsonFields.String(baseJson, "mainClass") : null;
            json["mainClass"] = JNode.CreateString(
                string.IsNullOrEmpty(mainClass) ? "net.minecraft.launchwrapper.Launch" : mainClass);
            JNode libraries = JNode.CreateArray();
            libraries.Add(LoaderProfileBuilder.EmbeddedLibraryNode(libraryName, localPath));
            for (int i = 0; i < selected.Libraries.Count; i++)
            {
                JNode lib = selected.Libraries.Get(i);
                string name = JsonFields.String(lib, "name");
                if (!string.IsNullOrEmpty(name))
                {
                    var node = JNode.CreateObject();
                    node["name"] = JNode.CreateString(name);
                    node["url"] = JNode.CreateString("https://libraries.minecraft.net/");
                    libraries.Add(node);
                }
            }

            json["libraries"] = libraries;
            LoaderProfileBuilder.AppendTweakClass(json, baseJson, TweakClass);
            await context.WriteVersionJsonAsync(json).ConfigureAwait(false);
        }

        private static async Task<List<LiteLoaderEntry>> FetchEntriesAsync(LoaderInstallContext context)
        {
            JNode array = await context.GetJsonFirstWorkingAsync(new List<string> { BmclapiListUrl }).ConfigureAwait(false);
            var result = new List<LiteLoaderEntry>();
            if (array == null || array.Type != JNodeType.Array)
            {
                throw new InvalidDataException(L.Loaders.ListFailed);
            }

            for (int i = 0; i < array.Count; i++)
            {
                JNode item = array.Get(i);
                if (!string.Equals(JsonFields.String(item, "mcversion"), context.McVersion, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                JNode build = JsonFields.Nav(item, "build");
                string version = JsonFields.String(build, "version") ?? JsonFields.String(item, "version");
                if (string.IsNullOrEmpty(version))
                {
                    continue;
                }

                string buildLabel = JsonFields.String(build, "build");
                string type = JsonFields.String(item, "type") ?? JsonFields.String(build, "stream");
                JNode libs = JsonFields.Nav(build, "libraries");
                result.Add(new LiteLoaderEntry
                {
                    Version = version,
                    BuildLabel = string.IsNullOrEmpty(buildLabel) ? version : buildLabel,
                    IsRelease = string.Equals(type, "RELEASE", StringComparison.OrdinalIgnoreCase),
                    Libraries = libs != null && libs.Type == JNodeType.Array ? libs : JNode.CreateArray(),
                });
            }

            return result;
        }

        private sealed class LiteLoaderEntry
        {
            public string Version { get; set; }
            public string BuildLabel { get; set; }
            public bool IsRelease { get; set; }
            public JNode Libraries { get; set; }
        }
    }
}
