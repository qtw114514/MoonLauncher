using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Updates
{
    public sealed class UpdateChecker
    {
        public const int DefaultSourceTimeoutMs = 15000;
        public const int DefaultGraceWindowMs = 2000;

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
            string currentVersion,
            CancellationToken cancellationToken = default(CancellationToken),
            int sourceTimeoutMs = DefaultSourceTimeoutMs,
            int graceWindowMs = DefaultGraceWindowMs)
        {
            if (sources == null || sources.Count == 0) throw new ArgumentException("at least one update source is required", "sources");
            if (channel != "stable" && channel != "beta") throw new ArgumentException("invalid update channel", "channel");
            if (identity == null) throw new ArgumentNullException("identity");
            cancellationToken.ThrowIfCancellationRequested();
            SemanticVersion current = SemanticVersion.Parse(currentVersion);
            IList<UpdatePublicKey> trustedKeys = _keys.GetTrustedKeys();
            if (trustedKeys.Count == 0) throw new InvalidDataException(L.Updates.NoTrustedKeys);

            var candidates = new List<SourceResult>();
            Exception lastError = null;
            long acceptedRevision = _revisions.GetRevision(channel);

            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                if (sourceTimeoutMs > 0)
                {
                    linked.CancelAfter(sourceTimeoutMs);
                }

                var pending = new List<Task<SourceResult>>();
                for (int i = 0; i < sources.Count; i++)
                {
                    pending.Add(FetchAsync(sources[i], trustedKeys, channel, linked.Token));
                }

                Task overallTimeout = sourceTimeoutMs > 0 ? Task.Delay(sourceTimeoutMs, linked.Token) : null;
                Task graceTask = null;

                try
                {
                    while (pending.Count > 0)
                    {
                        var waiters = new List<Task>(pending.Count + 2);
                        for (int i = 0; i < pending.Count; i++) waiters.Add(pending[i]);
                        if (overallTimeout != null) waiters.Add(overallTimeout);
                        if (graceTask != null) waiters.Add(graceTask);

                        Task finished = await Task.WhenAny(waiters).ConfigureAwait(false);
                        if (cancellationToken.IsCancellationRequested)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                        }

                        if (finished == graceTask || finished == overallTimeout)
                        {
                            linked.Cancel();
                            break;
                        }

                        var completed = (Task<SourceResult>)finished;
                        pending.Remove(completed);
                        SourceResult item = await completed.ConfigureAwait(false);
                        if (item.Canceled)
                        {
                            if (cancellationToken.IsCancellationRequested)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                            }

                            if (lastError == null) lastError = item.Error;
                            continue;
                        }

                        if (item.Error != null)
                        {
                            lastError = item.Error;
                            continue;
                        }

                        if (item.Feed.Revision < acceptedRevision)
                        {
                            lastError = new InvalidDataException(L.Updates.RevisionRollback);
                            continue;
                        }

                        try
                        {
                            _revisions.Commit(item.Feed);
                        }
                        catch (Exception ex)
                        {
                            MoonLauncher.Core.Logging.Log.Warn("update revision persistence failed: " + ex.Message);
                        }

                        if (item.Feed.Revision > acceptedRevision) acceptedRevision = item.Feed.Revision;
                        candidates.Add(item);
                        if (graceTask == null && pending.Count > 0)
                        {
                            if (graceWindowMs <= 0)
                            {
                                linked.Cancel();
                                break;
                            }

                            graceTask = Task.Delay(graceWindowMs, linked.Token);
                        }
                    }
                }
                finally
                {
                    linked.Cancel();
                }
            }

            if (candidates.Count == 0)
            {
                throw new InvalidDataException(L.Updates.AllSourcesFailed, lastError);
            }

            SourceResult best = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                UpdateArtifact artifact = FindArtifact(candidates[i].Feed, identity, current);
                candidates[i].BestArtifact = artifact;
                if (artifact != null && (best == null || Compare(candidates[i], best) > 0)) best = candidates[i];
            }

            if (best == null)
            {
                candidates.Sort(delegate(SourceResult left, SourceResult right) { return right.Feed.Revision.CompareTo(left.Feed.Revision); });
                best = candidates[0];
            }

            bool forced = best.BestArtifact != null && !string.IsNullOrEmpty(best.Feed.MinSupported) && current < SemanticVersion.Parse(best.Feed.MinSupported);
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
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (result == null || result.Artifact == null) throw new ArgumentException("no downloadable artifact", "result");
            if (result.CurrentVersion != null && SemanticVersion.Parse(result.Artifact.Version) < result.CurrentVersion)
            {
                throw new InvalidDataException(L.Updates.RevisionRollback);
            }

            string path = await new UpdateDownloader(_downloader).DownloadAsync(result.Artifact, destinationPath, progress, cancellationToken).ConfigureAwait(false);
            revisions.Commit(result.Feed);
            return path;
        }

        private async Task<SourceResult> FetchAsync(string url, IList<UpdatePublicKey> keys, string channel, CancellationToken cancellationToken)
        {
            try
            {
                string text = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                UpdateFeed feed = FeedCodec.DecodeAndVerify(text, keys);
                if (feed.Channel != channel) throw new InvalidDataException(L.Updates.ChannelMismatch);
                return new SourceResult { SourceUrl = url, Feed = feed };
            }
            catch (OperationCanceledException ex)
            {
                return new SourceResult { SourceUrl = url, Error = ex, Canceled = true };
            }
            catch (Exception ex)
            {
                return new SourceResult { SourceUrl = url, Error = ex };
            }
        }

        private static UpdateArtifact FindArtifact(UpdateFeed feed, UpdateIdentity identity, SemanticVersion current)
        {
            for (int i = 0; i < feed.Artifacts.Count; i++)
            {
                if (identity.Matches(feed.Artifacts[i]) && SemanticVersion.Parse(feed.Artifacts[i].Version).CompareTo(current) >= 0) return feed.Artifacts[i];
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
            public bool Canceled { get; set; }
        }
    }
}
