using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Content
{
    // 详情页数据；Body 为站点原文（HTML/Markdown），UI 决定怎么渲染
    public sealed class ProjectDetails
    {
        public ContentSource Source { get; set; }

        public string ProjectId { get; set; }

        public string Name { get; set; }

        public string Author { get; set; }

        public string Description { get; set; }

        public string Body { get; set; }

        public string WebUrl { get; set; }

        public long Downloads { get; set; }

        public string IconUrl { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        public DateTime? CreatedAtUtc { get; set; }

        public List<string> GameVersions { get; private set; }

        public List<ProjectFileEntry> Files { get; private set; }

        public List<string> Categories { get; private set; }

        public ProjectDetails()
        {
            GameVersions = new List<string>();
            Files = new List<ProjectFileEntry>();
            Categories = new List<string>();
        }
    }

    public sealed class ProjectFileEntry
    {
        public string FileId { get; set; }

        public string DisplayName { get; set; }

        public string FileName { get; set; }

        public string Url { get; set; }

        // 同一文件的备用下载地址，主地址失败后按序尝试
        public List<string> AltUrls { get; private set; }

        public string Sha1 { get; set; }

        public long Size { get; set; }

        public string ReleaseType { get; set; }

        public DateTimeOffset? PublishTime { get; set; }

        public List<string> GameVersions { get; private set; }

        public List<string> Loaders { get; private set; }

        public ProjectFileEntry()
        {
            Size = -1;
            AltUrls = new List<string>();
            GameVersions = new List<string>();
            Loaders = new List<string>();
        }
    }
}
