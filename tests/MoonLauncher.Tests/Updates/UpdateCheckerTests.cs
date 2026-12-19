using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class UpdateCheckerTests
    {
        private static readonly UpdateIdentity Identity = new UpdateIdentity("windows", "x64", "wpf");

        [Fact]
        public async Task ChecksSourcesInParallelAndSelectsHighestExactArtifact()
        {
            string oldEnvelope = UpdateTestData.Envelope(UpdateTestData.Feed("1.3.0", revision: 2));
            string newEnvelope = UpdateTestData.Envelope(UpdateTestData.Feed("1.4.0", revision: 3));
            var http = new UpdateHttp();
            int running = 0;
            int maximum = 0;
            http.TextHandler = async url =>
            {
                int current = Interlocked.Increment(ref running);
                InterlockedExtensions.Max(ref maximum, current);
                await Task.Delay(100);
                Interlocked.Decrement(ref running);
                return url.Contains("one") ? oldEnvelope : newEnvelope;
            };
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());

            UpdateCheckResult result = await checker.CheckAsync(new[] { "https://one.example/feed", "https://two.example/feed" }, "stable", Identity, "1.0.0");

            Assert.Equal("1.4.0", result.Artifact.Version);
            Assert.Equal(3, result.Feed.Revision);
            Assert.True(result.HasUpdate);
            Assert.True(maximum > 1);
            Assert.Equal(2, http.Requests.Count);
        }

        [Fact]
        public async Task InvalidSignatureDoesNotHideValidMirror()
        {
            var http = new UpdateHttp();
            http.Texts["https://bad.example/feed"] = UpdateTestData.Envelope(UpdateTestData.Feed("9.0.0")) + "x";
            http.Texts["https://good.example/feed"] = UpdateTestData.Envelope(UpdateTestData.Feed("1.4.0"));
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());

            UpdateCheckResult result = await checker.CheckAsync(new[] { "https://bad.example/feed", "https://good.example/feed" }, "stable", Identity, "1.0.0");

            Assert.Equal("1.4.0", result.Artifact.Version);
        }

        [Fact]
        public async Task ChannelMustMatchExactly()
        {
            var http = new UpdateHttp();
            http.Texts["https://feed.example"] = UpdateTestData.Envelope(UpdateTestData.Feed(channel: "beta"));
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());

            await Assert.ThrowsAsync<InvalidDataException>(() => checker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0"));
        }

        [Fact]
        public async Task NoArchitectureOrUiFallbackIsAllowed()
        {
            UpdateFeed feed = UpdateTestData.Feed();
            feed.Artifacts[0].Os = "linux";
            feed.Artifacts[0].Ui = "avalonia";
            feed.Artifacts[0].Package = "tar.gz";
            var http = new UpdateHttp();
            http.Texts["https://feed.example"] = UpdateTestData.Envelope(feed);
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());

            UpdateCheckResult result = await checker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0");

            Assert.Null(result.Artifact);
            Assert.False(result.HasUpdate);
        }

        [Fact]
        public async Task MinimumSupportedVersionForcesUpdate()
        {
            UpdateFeed feed = UpdateTestData.Feed("1.2.0");
            feed.MinSupported = "1.1.0";
            var http = new UpdateHttp();
            http.Texts["https://feed.example"] = UpdateTestData.Envelope(feed);
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());

            UpdateCheckResult result = await checker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0");

            Assert.True(result.IsForced);
        }

        [Fact]
        public async Task AcceptedRevisionCannotRollBack()
        {
            var revisions = new MemoryRevisionStore();
            revisions.Commit(UpdateTestData.Feed(revision: 5));
            var http = new UpdateHttp();
            http.Texts["https://feed.example"] = UpdateTestData.Envelope(UpdateTestData.Feed("9.0.0", revision: 4));
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());
            checker = new UpdateChecker(http, new Downloader(http, null), Keys(), revisions);

            await Assert.ThrowsAsync<InvalidDataException>(() => checker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0"));
        }

        [Fact]
        public async Task NoTrustedKeyMeansNoUpdateCheck()
        {
            var checker = new UpdateChecker(new UpdateHttp(), new Downloader(new UpdateHttp(), null), new MemoryTrustedKeys(), new MemoryRevisionStore());
            await Assert.ThrowsAsync<InvalidDataException>(() => checker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0"));
        }

        [Fact]
        public async Task SlowDeadSourceDoesNotBlockHealthyMirror()
        {
            string goodEnvelope = UpdateTestData.Envelope(UpdateTestData.Feed("1.5.0", revision: 4));
            var http = new UpdateHttp();
            var slowCanceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            http.TextHandlerWithToken = async (url, token) =>
            {
                if (url.Contains("slow"))
                {
                    try
                    {
                        await Task.Delay(30000, token);
                    }
                    catch (OperationCanceledException)
                    {
                        slowCanceled.TrySetResult(true);
                        throw;
                    }
                }

                return goodEnvelope;
            };
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());

            var watch = System.Diagnostics.Stopwatch.StartNew();
            UpdateCheckResult result = await checker.CheckAsync(
                new[] { "https://slow.example/feed", "https://fast.example/feed" },
                "stable",
                Identity,
                "1.0.0",
                CancellationToken.None,
                5000,
                150);
            watch.Stop();

            Assert.Equal("1.5.0", result.Artifact.Version);
            Assert.True(watch.ElapsedMilliseconds < 4000);
            Assert.Same(slowCanceled.Task, await Task.WhenAny(slowCanceled.Task, Task.Delay(2000)));
        }

        [Fact]
        public async Task CheckAsyncRespectsExternalCancellation()
        {
            var http = new UpdateHttp();
            http.TextHandlerWithToken = async (url, token) =>
            {
                await Task.Delay(30000, token);
                return string.Empty;
            };
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());
            using (var cts = new CancellationTokenSource(120))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    checker.CheckAsync(new[] { "https://hung.example/feed" }, "stable", Identity, "1.0.0", cts.Token, 10000, 150));
            }
        }

        private static MemoryTrustedKeys Keys()
        {
            var keys = new MemoryTrustedKeys();
            keys.Keys.Add(UpdateTestData.TrustedKey());
            return keys;
        }

        private static class InterlockedExtensions
        {
            public static void Max(ref int target, int value)
            {
                int current;
                do
                {
                    current = Volatile.Read(ref target);
                    if (current >= value) return;
                } while (Interlocked.CompareExchange(ref target, value, current) != current);
            }
        }
    }
}
