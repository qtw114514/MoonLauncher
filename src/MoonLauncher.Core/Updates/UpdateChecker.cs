using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Updates
{
    public sealed class UpdateChecker
    {
        private readonly IHttpClient _http;
        private readonly Downloader _downloader;
        private readonly ITrustedKeyStore _keys;
        private readonly IUpdateRevisionStore _revisions;

        public UpdateChecker(IHttpClient http, Downloader downloader, ITrustedKeyStore keys, IUpdateRevisionStore revisions)
        {
            _http = http;
            _downloader = downloader;
            _keys = keys;
            _revisions = revisions;
        }

        public async Task<UpdateCheckResult> CheckAsync(
            IList<string> sources,
            string channel,
            UpdateIdentity identity,
            string currentVersion)
        {
            if (sources == null || sources.Count == 0) throw new ArgumentException("at least one update source is required", "sources");
            if (channel != "stable" && channel != "beta") throw new ArgumentException("invalid update channel", "channel");
            if (identity == null) throw new ArgumentNullException("identity");
            SemanticVersion current = SemanticVersion.Parse(currentVersion);
            IList<UpdatePublicKey> trustedKeys = _keys.GetTrustedKeys();
            if (trustedKeys.Count == 0) throw new InvalidDataException(L.Updates.NoTrustedKeys);

            var requests = new List<Task<SourceResult>>();
            for (int i = 0; i < sources.Count; i++) requests.Add(FetchAsync(sources[i], trustedKeys, channel));
            SourceResult[] results = await Task.WhenAll(requests).ConfigureAwait(false);
            var candidates = new List<SourceResult>();
            Exception lastError = null;
            long acceptedRevision = _revisions.GetRevision(channel);
            for (int i = 0; i < results.Length; i++)
            {
                if (results[i].Error != null)
                {
                    lastError = results[i].Error;
                    continue;
                }

                if (results[i].Feed.Revision < acceptedRevision)
                {
                    lastError = new InvalidDataException(L.Updates.RevisionRollback);
                    continue;
                }

                candidates.Add(results[i]);
            }

            if (candidates.Count == 0)
            {
                throw new InvalidDataException(L.Updates.AllSourcesFailed, lastError);
            }

            SourceResult best = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                UpdateArtifact artifact = FindArtifact(candidates[i].Feed, identity);
                candidates[i].BestArtifact = artifact;
                if (artifact != null && (best == null || Compare(candidates[i], best) > 0)) best = candidates[i];
            }

            if (best == null)
            {
                candidates.Sort(delegate(SourceResult left, SourceResult right) { return right.Feed.Revision.CompareTo(left.Feed.Revision); });
                best = candidates[0];
            }

            bool forced = !string.IsNullOrEmpty(best.Feed.MinSupported) && current < SemanticVersion.Parse(best.Feed.MinSupported);
            return new UpdateCheckResult
            {
                Feed = best.Feed,
                Artifact = best.BestArtifact,
                SourceUrl = best.SourceUrl,
                CurrentVersion = current,
                IsForced = forced,
            };
        }

        public async Task<string> DownloadAndCommitAsync(
            UpdateCheckResult result,
            string destinationPath,
            IUpdateRevisionStore revisions,
            IProgress<long> progress = null,
            System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))
        {
            if (result == null || result.Artifact == null) throw new ArgumentException("no downloadable artifact", "result");
            string path = await new UpdateDownloader(_downloader).DownloadAsync(result.Artifact, destinationPath, progress, cancellationToken).ConfigureAwait(false);
            revisions.Commit(result.Feed);
            return path;
        }

        private async Task<SourceResult> FetchAsync(string url, IList<UpdatePublicKey> keys, string channel)
        {
            try
            {
                string text = await _http.GetStringAsync(url).ConfigureAwait(false);
                UpdateFeed feed = FeedCodec.DecodeAndVerify(text, keys);
                if (feed.Channel != channel) throw new InvalidDataException(L.Updates.ChannelMismatch);
                return new SourceResult { SourceUrl = url, Feed = feed };
            }
            catch (Exception ex)
            {
                return new SourceResult { SourceUrl = url, Error = ex };
            }
        }

        private static UpdateArtifact FindArtifact(UpdateFeed feed, UpdateIdentity identity)
        {
            for (int i = 0; i < feed.Artifacts.Count; i++)
            {
                if (identity.Matches(feed.Artifacts[i])) return feed.Artifacts[i];
            }

            return null;
        }

        private static int Compare(SourceResult left, SourceResult right)
        {
            int result = SemanticVersion.Parse(left.BestArtifact.Version).CompareTo(SemanticVersion.Parse(right.BestArtifact.Version));
            return result != 0 ? result : left.Feed.Revision.CompareTo(right.Feed.Revision);
        }

        private sealed class SourceResult
        {
            public string SourceUrl { get; set; }
            public UpdateFeed Feed { get; set; }
            public UpdateArtifact BestArtifact { get; set; }
            public Exception Error { get; set; }
        }
    }
}
