using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Content
{
    // 搜索列表里的一行；两个源共用同一形状，VM 合并展示
    public sealed class SearchHit
    {
        public ContentSource Source { get; set; }

        public string ProjectId { get; set; }

        public string Name { get; set; }

        public string Author { get; set; }

        public string Description { get; set; }

        public string LoaderLabel { get; set; }

        public long Downloads { get; set; }

        public string IconUrl { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        public DateTime? CreatedAtUtc { get; set; }

        public List<string> GameVersions { get; set; }

        public List<string> Categories { get; private set; }

        public SearchHit()
        {
            GameVersions = new List<string>();
            Categories = new List<string>();
        }
    }
}
