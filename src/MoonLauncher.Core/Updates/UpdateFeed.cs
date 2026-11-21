using System;
using System.Collections.Generic;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Updates
{
    public sealed class UpdateIdentity
    {
        public UpdateIdentity(string os, string arch, string ui)
        {
            Os = os;
            Arch = arch;
            Ui = ui;
        }

        public string Os { get; private set; }
        public string Arch { get; private set; }
        public string Ui { get; private set; }

        public bool Matches(UpdateArtifact artifact)
        {
            return artifact != null
                && string.Equals(Os, artifact.Os, StringComparison.Ordinal)
                && string.Equals(Arch, artifact.Arch, StringComparison.Ordinal)
                && string.Equals(Ui, artifact.Ui, StringComparison.Ordinal);
        }

        public override string ToString()
        {
            return Os + "/" + Arch + "/" + Ui;
        }
    }

    public sealed class UpdateArtifact
    {
        public string Os { get; set; }
        public string Arch { get; set; }
        public string Ui { get; set; }
        public string Version { get; set; }
        public string Package { get; set; }
        public long Size { get; set; }
        public string Sha256 { get; set; }
        public IList<string> Urls { get; set; }

        public UpdateArtifact()
        {
            Urls = new List<string>();
        }
    }

    public sealed class UpdateFeed
    {
        public string Channel { get; set; }
        public long Revision { get; set; }
        public DateTime Updated { get; set; }
        public string MinSupported { get; set; }
        public string Notes { get; set; }
        public JNode Config { get; set; }
        public IList<UpdateArtifact> Artifacts { get; set; }

        public UpdateFeed()
        {
            Artifacts = new List<UpdateArtifact>();
        }
    }

    public sealed class UpdateCheckResult
    {
        public UpdateFeed Feed { get; set; }
        public UpdateArtifact Artifact { get; set; }
        public string SourceUrl { get; set; }
        public SemanticVersion CurrentVersion { get; set; }
        public bool IsForced { get; set; }
        public bool HasUpdate
        {
            get
            {
                return Artifact != null && SemanticVersion.Parse(Artifact.Version) > CurrentVersion;
            }
        }
    }
}
