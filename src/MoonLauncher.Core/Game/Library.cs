using System;
using System.Collections.Generic;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    // libraries 数组里一项的统一视图；旧格式（natives 字段）与 1.19+（natives- 开头的 classifier）都归到 IsNative
    public sealed class Library
    {
        public JNode Json { get; private set; }
        public MavenName Maven { get; private set; }
        public string Name { get { return JsonFields.String(Json, "name"); } }

        public bool Allowed
        {
            get { return LaunchRules.Allows(JsonFields.Nav(Json, "rules")); }
        }

        public bool IsLegacyNative
        {
            get { return JsonFields.Nav(Json, "natives") != null; }
        }

        // 所有平台的 native classifier；这类 jar 不能进 classpath
        public bool IsNative
        {
            get { return IsLegacyNative || LaunchRules.IsNativeClassifier(Maven != null ? Maven.Classifier : null); }
        }

        // 当前平台/架构的 native；只有这类需要下载并解压
        public bool IsNativeForCurrentPlatform
        {
            get { return IsLegacyNative || LaunchRules.IsNativeClassifierForCurrentPlatform(Maven != null ? Maven.Classifier : null); }
        }

        public static Library FromJson(JNode json)
        {
            if (json == null || json.Type != JNodeType.Object)
            {
                return null;
            }

            return new Library
            {
                Json = json,
                Maven = MavenName.Parse(JsonFields.String(json, "name")),
            };
        }

        // 主构件；旧格式原生库没有主构件
        public RemoteFile MainArtifact(string librariesDir)
        {
            if (Maven == null)
            {
                return null;
            }

            JNode artifact = JsonFields.Nav(JsonFields.Nav(Json, "downloads"), "artifact");
            if (artifact != null)
            {
                string path = JsonFields.String(artifact, "path") ?? Maven.RelativePath;
                return RemoteFile.Create(
                    RemoteFile.CombineLibrariesPath(librariesDir, path),
                    JsonFields.String(artifact, "sha1"),
                    JsonFields.Long(artifact, "size", -1),
                    MirrorUrls.LibraryArtifactUrls(JsonFields.String(artifact, "url"), path));
            }

            if (IsLegacyNative)
            {
                return null;
            }

            string baseUrl = JsonFields.String(Json, "url") ?? "https://libraries.minecraft.net/";
            if (!baseUrl.EndsWith("/", StringComparison.Ordinal))
            {
                baseUrl += "/";
            }

            return RemoteFile.Create(
                RemoteFile.CombineLibrariesPath(librariesDir, Maven.RelativePath),
                JsonFields.String(Json, "sha1"),
                JsonFields.Long(Json, "size", -1),
                MirrorUrls.LibraryArtifactUrls(baseUrl + Maven.RelativePath, Maven.RelativePath));
        }

        // 旧格式原生库的下载项；当前平台没有对应 classifier 时返回 null
        public RemoteFile NativeArtifact(string librariesDir)
        {
            if (!IsLegacyNative)
            {
                return null;
            }

            string classifier = CurrentPlatformClassifier();
            if (classifier == null)
            {
                return null;
            }

            JNode classifiers = JsonFields.Nav(JsonFields.Nav(Json, "downloads"), "classifiers");
            JNode file = JsonFields.Nav(classifiers, classifier);
            if (file != null)
            {
                string path = JsonFields.String(file, "path")
                    ?? Maven.RelativePath.Replace(Maven.FileName, Maven.Artifact + "-" + Maven.Version + "-" + classifier + "." + Maven.Extension);
                return RemoteFile.Create(
                    RemoteFile.CombineLibrariesPath(librariesDir, path),
                    JsonFields.String(file, "sha1"),
                    JsonFields.Long(file, "size", -1),
                    MirrorUrls.LibraryArtifactUrls(JsonFields.String(file, "url"), path));
            }

            // 比 downloads 表更老的 JSON 只有 url 前缀
            var nativeMaven = MavenName.Parse(Maven.Group + ":" + Maven.Artifact + ":" + Maven.Version + ":" + classifier);
            string baseUrl = JsonFields.String(Json, "url") ?? "https://libraries.minecraft.net/";
            if (!baseUrl.EndsWith("/", StringComparison.Ordinal))
            {
                baseUrl += "/";
            }

            return RemoteFile.Create(
                RemoteFile.CombineLibrariesPath(librariesDir, nativeMaven.RelativePath),
                null,
                -1,
                MirrorUrls.LibraryArtifactUrls(baseUrl + nativeMaven.RelativePath, nativeMaven.RelativePath));
        }

        // natives 字段里当前平台的 classifier；${arch} 按 JVM 位数取 32 / 64
        public string CurrentPlatformClassifier()
        {
            string classifier = JsonFields.String(JsonFields.Nav(Json, "natives"), LaunchRules.CurrentOsName);
            if (classifier == null)
            {
                return null;
            }

            return classifier.Replace("${arch}", PlatformInfo.Is64Bit ? "64" : "32");
        }
    }
}
