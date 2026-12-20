using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class DownloaderTests : IDisposable
    {
        private readonly string _dir;

        public DownloaderTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-downloader-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task ResumeAppendsToExistingTempFile()
        {
            byte[] content = RandomBytes(50000, 1);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);

            string dest = Path.Combine(_dir, "a.bin");
            File.WriteAllBytes(dest + ".mltmp", content.Take(1000).ToArray());

            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "u1", content), null, CancellationToken.None);

            Assert.Equal("u1", used);
            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.Equal(1000L, route.RangeFroms[0]);
            Assert.False(File.Exists(dest + ".mltmp"));
        }

        [Fact]
        public async Task FullRewriteWhenServerIgnoresRange()
        {
            byte[] content = RandomBytes(50000, 2);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);
            route.SupportsRanges = false;

            string dest = Path.Combine(_dir, "b.bin");
            File.WriteAllBytes(dest + ".mltmp", RandomBytes(1000, 3));

            var downloader = new Downloader(fake, null);
            await downloader.DownloadFileAsync(Item(dest, "u1", content), null, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.Equal(1000L, route.RangeFroms[0]);
            Assert.False(File.Exists(dest + ".mltmp"));
        }

        [Fact]
        public async Task KnownSizeRejectsReportedOversizeAndLeavesNoArtifacts()
        {
            byte[] content = RandomBytes(8192, 11);
            var fake = new FakeRangeHttp();
            fake.Add("u1", content);
            string dest = Path.Combine(_dir, "oversize-reported.bin");
            var item = new DownloadItem { LocalPath = dest, Size = 1024 };
            item.Urls.Add("u1");

            await Assert.ThrowsAsync<IOException>(() =>
                new Downloader(fake, null).DownloadFileAsync(item, null, CancellationToken.None));

            Assert.False(File.Exists(dest));
            Assert.False(File.Exists(dest + ".mltmp"));
        }

        [Fact]
        public async Task KnownSizeStopsUnknownLengthStreamAtHardLimitAndCleansUp()
        {
            byte[] content = RandomBytes(256 * 1024, 12);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);
            route.SupportsRanges = false;
            route.ReportedTotalOverride = -1;
            string dest = Path.Combine(_dir, "oversize-stream.bin");
            var item = new DownloadItem { LocalPath = dest, Size = 4096 };
            item.Urls.Add("u1");

            await Assert.ThrowsAsync<IOException>(() =>
                new Downloader(fake, null).DownloadFileAsync(item, null, CancellationToken.None));

            Assert.False(File.Exists(dest));
            Assert.False(File.Exists(dest + ".mltmp"));
            Assert.Equal(2, route.Requests);
        }

        [Fact]
        public async Task CompleteTempFileIsValidatedAfter416()
        {
            byte[] content = RandomBytes(50000, 4);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);

            string dest = Path.Combine(_dir, "c.bin");
            File.WriteAllBytes(dest + ".mltmp", content);

            var downloader = new Downloader(fake, null);
            await downloader.DownloadFileAsync(Item(dest, "u1", content), null, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.Equal(1, route.Requests);
            Assert.False(File.Exists(dest + ".mltmp"));
        }

        [Fact]
        public async Task SmallFileIsNotSegmented()
        {
            byte[] content = RandomBytes(1024 * 1024, 5);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);

            string dest = Path.Combine(_dir, "d.bin");
            var downloader = new Downloader(fake, null);
            await downloader.DownloadFileAsync(Item(dest, "u1", content), null, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.Equal(1, route.Requests);
        }

        [Fact]
        public async Task LargeFileIsSegmentedAndMerged()
        {
            byte[] content = RandomBytes(5 * 1024 * 1024, 6);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);

            string dest = Path.Combine(_dir, "e.bin");
            var downloader = new Downloader(fake, null);
            await downloader.DownloadFileAsync(Item(dest, "u1", content), null, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.Equal(2, route.Requests);
            Assert.Contains(2621439, route.RangeTos);
            Assert.Contains(2621440, route.RangeFroms);
            Assert.False(File.Exists(dest + ".mltmp"));
            Assert.Empty(Directory.GetFiles(_dir, "*.part*"));
        }

        [Fact]
        public async Task LargeFileUsesSixteenDirectSegments()
        {
            byte[] content = RandomBytes(40 * 1024 * 1024, 61);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u16", content);

            string dest = Path.Combine(_dir, "sixteen.bin");
            var downloader = new Downloader(fake, null);
            await downloader.DownloadFileAsync(Item(dest, "u16", content), null, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.Equal(16, route.Requests);
            Assert.Contains(15L * 2621440L, route.RangeFroms);
            Assert.False(File.Exists(dest + ".mltmp"));
            Assert.Empty(Directory.GetFiles(_dir, "*.seg"));
            Assert.Empty(Directory.GetFiles(_dir, "*.part*"));
        }

        [Fact]
        public async Task SegmentedDownloadResumesCompletedSegmentsAcrossSources()
        {
            byte[] content = RandomBytes(10 * 1024 * 1024, 62);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route bad = fake.Add("bad-large", content);
            fake.Add("good-large", content);
            int segmentTwoCalls = 0;
            bad.ErrorForRange = (from, to) =>
                from == 2L * 2097152L && Interlocked.Increment(ref segmentTwoCalls) <= 2
                    ? new HttpRequestException("segment boom")
                    : null;

            string dest = Path.Combine(_dir, "resume-segments.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "bad-large", "good-large", content), null, CancellationToken.None);

            Assert.Equal("good-large", used);
            Assert.Equal(2, segmentTwoCalls);
            Assert.Equal(1, bad.RangeFroms.Count(f => f == 2097152L));
            Assert.DoesNotContain(2097152L, fake.Routes["good-large"].RangeFroms);
            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.Empty(Directory.GetFiles(_dir, "*.seg"));
            Assert.Empty(Directory.GetFiles(_dir, "*.part*"));
        }

        [Fact]
        public async Task NormalErrorRetriesSameUrlTwiceThenSwitches()
        {
            byte[] content = RandomBytes(1000, 7);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route bad = fake.Add("bad", content);
            bad.Errors.Enqueue(new HttpRequestException("boom"));
            bad.Errors.Enqueue(new HttpRequestException("boom"));
            fake.Add("good", content);

            string dest = Path.Combine(_dir, "f.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "bad", "good", content), null, CancellationToken.None);

            Assert.Equal("good", used);
            Assert.Equal(2, bad.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task ForbiddenSwitchesSourceImmediately()
        {
            byte[] content = RandomBytes(1000, 8);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route gone = fake.Add("gone", content);
            gone.Errors.Enqueue(new HttpStatusException(403, "gone", string.Empty));
            fake.Add("good", content);

            string dest = Path.Combine(_dir, "g.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "gone", "good", content), null, CancellationToken.None);

            Assert.Equal("good", used);
            Assert.Equal(1, gone.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task RateLimitedAutoReconnectsAndSucceeds()
        {
            byte[] content = RandomBytes(1000, 81);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route limited = fake.Add("limited", content);
            limited.Errors.Enqueue(new HttpStatusException(429, "limited", string.Empty));

            int waits = 0;
            var options = new DownloadOptions
            {
                OfflineWait = (error, ct) =>
                {
                    waits++;
                    return Task.CompletedTask;
                },
            };

            string dest = Path.Combine(_dir, "rate-limited.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "limited", content), options, CancellationToken.None);

            Assert.Equal("limited", used);
            Assert.Equal(1, waits);
            Assert.Equal(2, limited.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task HashMismatchSwitchesSource()
        {
            byte[] correct = RandomBytes(1000, 9);
            byte[] corrupted = RandomBytes(1000, 10);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route bad = fake.Add("bad", corrupted);
            fake.Add("good", correct);

            string dest = Path.Combine(_dir, "h.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "bad", "good", correct), null, CancellationToken.None);

            Assert.Equal("good", used);
            Assert.Equal(2, bad.Requests);
            Assert.Equal(correct, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task AllSourcesFailingThrowsLocalizedError()
        {
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route bad = fake.Add("bad", RandomBytes(1000, 11));
            bad.Errors.Enqueue(new HttpRequestException("boom"));
            bad.Errors.Enqueue(new HttpRequestException("boom"));

            string dest = Path.Combine(_dir, "i.bin");
            var downloader = new Downloader(fake, null);
            var error = await Assert.ThrowsAsync<IOException>(() =>
                downloader.DownloadFileAsync(Item(dest, "bad", RandomBytes(1000, 11)), null, CancellationToken.None));

            Assert.StartsWith(L.Http.AllSourcesFailed, error.Message);
            Assert.False(File.Exists(dest));
        }

        [Fact]
        public async Task BatchDeduplicatesAndAggregatesFailures()
        {
            byte[] content = RandomBytes(1000, 12);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route ok = fake.Add("ok", content);
            FakeRangeHttp.Route duplicate = fake.Add("ok2", content);
            FakeRangeHttp.Route bad = fake.Add("bad", content);
            bad.Errors.Enqueue(new HttpRequestException("boom"));
            bad.Errors.Enqueue(new HttpRequestException("boom"));

            string goodPath = Path.Combine(_dir, "batch-a.bin");
            string dupPath = MoonLauncher.Core.Platform.PlatformInfo.IsWindows
                ? Path.Combine(_dir, "BATCH-A.BIN")
                : goodPath;
            string badPath = Path.Combine(_dir, "batch-b.bin");
            var items = new List<DownloadItem>
            {
                Item(goodPath, "ok", content),
                Item(dupPath, "ok2", content),
                Item(badPath, "bad", content),
            };

            var downloader = new Downloader(fake, null);
            var error = await Assert.ThrowsAsync<IOException>(() =>
                downloader.RunAsync(items, null, CancellationToken.None));

            Assert.StartsWith(L.Http.AllSourcesFailed, error.Message);
            Assert.Equal(content, File.ReadAllBytes(goodPath));
            Assert.False(File.Exists(badPath));
            Assert.Equal(1, ok.Requests);
            Assert.Equal(0, duplicate.Requests);
        }

        [Fact]
        public async Task BatchSkipsAlreadyValidFiles()
        {
            byte[] content = RandomBytes(1000, 13);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);

            string dest = Path.Combine(_dir, "j.bin");
            File.WriteAllBytes(dest, content);

            var downloader = new Downloader(fake, null);
            await downloader.RunAsync(new List<DownloadItem> { Item(dest, "u1", content) }, null, CancellationToken.None);

            Assert.Equal(0, route.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task CheckpointBlocksCopyLoop()
        {
            byte[] content = RandomBytes(1000, 14);
            var fake = new FakeRangeHttp();
            fake.Add("u1", content);

            string dest = Path.Combine(_dir, "k.bin");
            var gate = new ManualResetEventSlim(false);
            var options = new DownloadOptions { Checkpoint = () => gate.Wait() };

            var downloader = new Downloader(fake, null);
            Task task = Task.Run(() => downloader.DownloadFileAsync(Item(dest, "u1", content), options, CancellationToken.None));

            await Task.Delay(300);
            Assert.False(task.IsCompleted);

            gate.Set();
            await task;
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task CandidateExpanderIsUsedWhenMirrorEnabled()
        {
            byte[] content = RandomBytes(1000, 15);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route primary = fake.Add("primary-url", content);
            primary.Errors.Enqueue(new HttpRequestException("boom"));
            primary.Errors.Enqueue(new HttpRequestException("boom"));
            fake.Add("mirror-url", content);

            bool called = false;
            var options = new DownloadOptions
            {
                CandidateExpander = primaryUrl =>
                {
                    called = true;
                    Assert.Equal("primary-url", primaryUrl);
                    return new List<string> { "primary-url", "mirror-url" };
                },
            };

            string dest = Path.Combine(_dir, "l.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "primary-url", content), options, CancellationToken.None);

            Assert.True(called);
            Assert.Equal("mirror-url", used);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task CandidateExpanderIsSkippedWhenMirrorDisabled()
        {
            byte[] content = RandomBytes(1000, 16);
            var fake = new FakeRangeHttp();
            fake.Add("primary-url", content);

            bool called = false;
            var options = new DownloadOptions
            {
                CandidateExpander = primaryUrl =>
                {
                    called = true;
                    return new List<string> { "mirror-url" };
                },
            };

            string dest = Path.Combine(_dir, "m.bin");
            var item = Item(dest, "primary-url", content);
            item.UseMirror = false;

            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(item, options, CancellationToken.None);

            Assert.False(called);
            Assert.Equal("primary-url", used);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task BatchDefaultsToCpuAdaptiveConcurrentFiles()
        {
            var fake = new MoonLauncher.Tests.Game.FakeHttpClient { OpenRangeDelayMilliseconds = 150 };
            var items = new List<DownloadItem>();
            for (int i = 0; i < 80; i++)
            {
                byte[] content = RandomBytes(1000 + i, 100 + i);
                string url = "https://cdn.test/" + i;
                fake.Blobs[url] = content;
                items.Add(Item(Path.Combine(_dir, "default-" + i + ".bin"), url, content));
            }

            await new Downloader(fake, null).RunAsync(items, null, CancellationToken.None);

            int expected = Math.Min(32, Math.Max(1, Environment.ProcessorCount * 4));
            Assert.Equal(expected, fake.MaxActiveRanges);
        }

        [Fact]
        public async Task BatchClampsConfiguredConcurrencyToOneHundredTwentyEight()
        {
            var fake = new MoonLauncher.Tests.Game.FakeHttpClient { OpenRangeDelayMilliseconds = 500 };
            var items = new List<DownloadItem>();
            for (int i = 0; i < 140; i++)
            {
                byte[] content = RandomBytes(1000 + i, 200 + i);
                string url = "https://cdn.test/clamped-" + i;
                fake.Blobs[url] = content;
                items.Add(Item(Path.Combine(_dir, "clamped-" + i + ".bin"), url, content));
            }

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "threads.json"));
            settings.Set("download.threads", 999);
            await new Downloader(fake, settings).RunAsync(items, null, CancellationToken.None);

            Assert.Equal(128, fake.MaxActiveRanges);
        }

        [Fact]
        public async Task IsolatedDownloadersShareGlobalLimitAndLoweringItDoesNotInterruptActiveFiles()
        {
            var fake = new FakeRangeHttp();
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var twoStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int started = 0;
            var firstItems = new List<DownloadItem>();
            var secondItems = new List<DownloadItem>();
            for (int i = 0; i < 4; i++)
            {
                byte[] content = RandomBytes(1000 + i, 230 + i);
                string url = "https://global.test/file-" + i;
                fake.Add(url, content).StreamFactory = bytes =>
                {
                    if (Interlocked.Increment(ref started) == 2)
                    {
                        twoStarted.TrySetResult(true);
                    }

                    return new BlockingStream(
                        bytes,
                        new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),
                        release);
                };
                DownloadItem item = Item(Path.Combine(_dir, "global-" + i + ".bin"), url, content);
                (i < 2 ? firstItems : secondItems).Add(item);
            }

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "global-threads.json"));
            settings.Set("download.threads", 2);
            var first = new Downloader(fake, settings);
            Downloader second = first.CreateIsolated();
            Task firstBatch = first.RunAsync(firstItems, null, CancellationToken.None);
            Task secondBatch = second.RunAsync(secondItems, null, CancellationToken.None);
            Task reachedLimit = await Task.WhenAny(twoStarted.Task, Task.Delay(5000));
            Assert.Same(twoStarted.Task, reachedLimit);
            await Task.Delay(150);
            Assert.Equal(2, Volatile.Read(ref started));

            settings.Set("download.threads", 1);
            await Task.Delay(100);
            Assert.Equal(2, Volatile.Read(ref started));
            Assert.False(firstBatch.IsCompleted);
            Assert.False(secondBatch.IsCompleted);

            release.TrySetResult(true);
            await Task.WhenAll(firstBatch, secondBatch);
            Assert.Equal(4, Volatile.Read(ref started));
        }

        [Fact]
        public async Task CancellingGlobalSlotWaitDoesNotStartFileOrLeakSlot()
        {
            byte[] firstContent = RandomBytes(1000, 241);
            byte[] secondContent = RandomBytes(1001, 242);
            byte[] thirdContent = RandomBytes(1002, 243);
            var fake = new FakeRangeHttp();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fake.Add("https://limit.test/first", firstContent).StreamFactory = bytes => new BlockingStream(bytes, started, release);
            FakeRangeHttp.Route secondRoute = fake.Add("https://limit.test/second", secondContent);
            FakeRangeHttp.Route thirdRoute = fake.Add("https://limit.test/third", thirdContent);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "cancel-limit.json"));
            settings.Set("download.threads", 1);
            var first = new Downloader(fake, settings);
            var second = new Downloader(fake, settings);
            Task firstDownload = first.DownloadFileAsync(
                Item(Path.Combine(_dir, "limit-first.bin"), "https://limit.test/first", firstContent), null, CancellationToken.None);
            await started.Task;
            using (var cancellation = new CancellationTokenSource())
            {
                Task waiting = second.DownloadFileAsync(
                    Item(Path.Combine(_dir, "limit-second.bin"), "https://limit.test/second", secondContent), null, cancellation.Token);
                await Task.Delay(75);
                cancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
            }

            release.TrySetResult(true);
            await firstDownload;
            await second.DownloadFileAsync(
                Item(Path.Combine(_dir, "limit-third.bin"), "https://limit.test/third", thirdContent), null, CancellationToken.None);
            Assert.Equal(0, secondRoute.Requests);
            Assert.Equal(1, thirdRoute.Requests);
        }

        [Fact]
        public async Task ProgressReportsActualSourceHostAndUnknownTotal()
        {
            byte[] content = RandomBytes(200000, 240);
            var fake = new FakeRangeHttp();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            const string url = "https://mirror.example/file.bin";
            fake.Add(url, content).StreamFactory = bytes => new BlockingStream(bytes, started, release);
            var downloader = new Downloader(fake, null);
            string source = null;
            long total = 0;
            downloader.ProgressChanged += p =>
            {
                source = p.SourceName;
                total = p.TotalBytes;
            };
            DownloadItem item = Item(Path.Combine(_dir, "unknown-total.bin"), url, content);
            item.Size = -1;
            item.Sha1 = null;

            Task<string> task = downloader.DownloadFileAsync(item, null, CancellationToken.None);
            await started.Task;
            await Task.Delay(850);
            release.TrySetResult(true);
            await task;

            Assert.Equal("mirror.example", source);
            Assert.Equal(-1, total);
        }

        [Fact]
        public async Task ResumeSpeedExcludesHistoricalBytes()
        {
            byte[] content = RandomBytes(200000, 241);
            var fake = new FakeRangeHttp();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            const string url = "https://mirror.example/resume.bin";
            fake.Add(url, content).StreamFactory = bytes => new BlockingStream(bytes, started, release, true);
            string dest = Path.Combine(_dir, "resume-speed.bin");
            File.WriteAllBytes(dest + ".mltmp", content.Take(100000).ToArray());
            var downloader = new Downloader(fake, null);
            double? speed = null;
            downloader.ProgressChanged += p => speed = p.SpeedBytesPerSecond;

            Task<string> task = downloader.DownloadFileAsync(Item(dest, url, content), null, CancellationToken.None);
            await started.Task;
            await Task.Delay(850);
            double? observedSpeed = speed;
            release.TrySetResult(true);
            await task;

            Assert.Equal(0, observedSpeed);
        }

        [Fact]
        public async Task ProgressDoesNotCountBytesFromFailedAttempts()
        {
            byte[] correct = RandomBytes(200000, 80);
            byte[] corrupted = RandomBytes(correct.Length, 81);
            var fake = new FakeRangeHttp();
            fake.Add("bad-progress", corrupted);
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fake.Add("good-progress", correct).StreamFactory = bytes => new BlockingStream(bytes, started, release);
            var downloader = new Downloader(fake, null);
            long received = 0;
            downloader.ProgressChanged += p => received = p.ReceivedBytes;
            string dest = Path.Combine(_dir, "progress.bin");

            Task<string> task = downloader.DownloadFileAsync(
                Item(dest, "bad-progress", "good-progress", correct), null, CancellationToken.None);
            await started.Task;
            await Task.Delay(850);
            long observed = received;
            release.SetResult(true);
            Assert.Equal("good-progress", await task);

            Assert.True(observed > 0);
            Assert.True(observed <= correct.Length, "reported " + observed + " for " + correct.Length + " bytes");
        }

        [Fact]
        public async Task OfficialOnlySkipsPreExpandedMirrorDuringDownload()
        {
            byte[] content = RandomBytes(1000, 90);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route mirror = fake.Add("https://bmclapi2.bangbang93.com/maven/mod.jar", content);
            fake.Add("https://libraries.minecraft.net/mod.jar", content);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "official-only.json"));
            settings.Set("download.gameSource", MirrorRules.ModeOfficialOnly);
            var options = new DownloadOptions
            {
                CandidateExpander = new MirrorRules(settings).CreateExpander(MirrorRules.ModeOfficialOnly),
            };
            var item = Item(Path.Combine(_dir, "official-only.bin"), new[]
            {
                "https://bmclapi2.bangbang93.com/maven/mod.jar",
                "https://libraries.minecraft.net/mod.jar",
            }, content);

            string used = await new Downloader(fake, settings).DownloadFileAsync(item, options, CancellationToken.None);

            Assert.Equal("https://libraries.minecraft.net/mod.jar", used);
            Assert.Equal(0, mirror.Requests);
        }

        [Fact]
        public async Task DefaultSlowWatchdogSwitchesSourceAtTenSeconds()
        {
            byte[] content = RandomBytes(300000, 91);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route slow = fake.Add("default-slow", content);
            slow.StreamFactory = bytes => new SlowStream(bytes, 512, 100);
            fake.Add("default-fast", content);
            string dest = Path.Combine(_dir, "default-slow.bin");

            string used = await new Downloader(fake, null).DownloadFileAsync(
                Item(dest, "default-slow", "default-fast", content), null, CancellationToken.None);

            Assert.Equal("default-fast", used);
            Assert.Equal(1, slow.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task SlowSourceIsAbandonedForFasterSource()
        {
            byte[] content = RandomBytes(512 * 1024, 20);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route slow = fake.Add("slow", content);
            slow.StreamFactory = bytes => new SlowStream(bytes, 4096, 50);
            fake.Add("fast", content);

            string dest = Path.Combine(_dir, "slow.bin");
            var downloader = new Downloader(fake, null, TimeSpan.FromMilliseconds(300), 128 * 1024 * 300 / 1000);
            string used = await downloader.DownloadFileAsync(Item(dest, "slow", "fast", content), null, CancellationToken.None);

            Assert.Equal("fast", used);
            Assert.Equal(1, slow.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task FastSourceIsNotTrippedBySlowWatchdog()
        {
            byte[] content = RandomBytes(1024 * 1024, 21);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);

            string dest = Path.Combine(_dir, "fast.bin");
            var downloader = new Downloader(fake, null, TimeSpan.FromMilliseconds(250), 256 * 1024);
            string used = await downloader.DownloadFileAsync(Item(dest, "u1", content), null, CancellationToken.None);

            Assert.Equal("u1", used);
            Assert.Equal(1, route.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task PausedDownloadDoesNotTripSlowWatchdog()
        {
            byte[] content = RandomBytes(600 * 1024, 22);
            var fake = new FakeRangeHttp();
            fake.Add("u1", content);

            string dest = Path.Combine(_dir, "paused.bin");
            int checkpointCalls = 0;
            var options = new DownloadOptions
            {
                // 第二次进检查点时模拟暂停 1 秒，超过 250ms 看门狗窗口
                Checkpoint = () =>
                {
                    if (Interlocked.Increment(ref checkpointCalls) == 2)
                    {
                        Thread.Sleep(1000);
                    }
                },
            };

            var downloader = new Downloader(fake, null, TimeSpan.FromMilliseconds(250), 256 * 1024);
            string used = await downloader.DownloadFileAsync(Item(dest, "u1", content), options, CancellationToken.None);

            Assert.Equal("u1", used);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task DeadDnsSourceSwitchesWithoutOfflineWait()
        {
            byte[] content = RandomBytes(1000, 30);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route dead = fake.Add("dead", content);
            dead.Errors.Enqueue(new HttpRequestException("dns", new SocketException((int)SocketError.HostNotFound)));
            dead.Errors.Enqueue(new HttpRequestException("dns", new SocketException((int)SocketError.HostNotFound)));
            fake.Add("good", content);

            int offlineWaits = 0;
            var options = new DownloadOptions
            {
                OfflineWait = (error, ct) =>
                {
                    offlineWaits++;
                    return Task.CompletedTask;
                },
            };

            string dest = Path.Combine(_dir, "dead.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "dead", "good", content), options, CancellationToken.None);

            Assert.Equal("good", used);
            Assert.Equal(0, offlineWaits);
            Assert.Equal(2, dead.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task SingleSourceOfflineErrorSwitchesToBackupWithoutOfflineWait()
        {
            byte[] content = RandomBytes(1000, 31);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route flaky = fake.Add("flaky", content);
            flaky.Errors.Enqueue(new TimeoutException());
            fake.Add("good", content);

            int offlineWaits = 0;
            var options = new DownloadOptions
            {
                OfflineWait = (error, ct) =>
                {
                    offlineWaits++;
                    return Task.CompletedTask;
                },
            };

            string dest = Path.Combine(_dir, "flaky.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "flaky", "good", content), options, CancellationToken.None);

            Assert.Equal("good", used);
            Assert.Equal(1, flaky.Requests);
            Assert.Equal(0, offlineWaits);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task OfflineRetriesAreBoundedWhenAllSourcesOffline()
        {
            byte[] content = RandomBytes(1000, 31);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route first = fake.Add("flaky-1", content);
            first.Errors.Enqueue(new TimeoutException());
            first.Errors.Enqueue(new TimeoutException());
            FakeRangeHttp.Route second = fake.Add("flaky-2", content);
            second.Errors.Enqueue(new TimeoutException());

            int offlineWaits = 0;
            var options = new DownloadOptions
            {
                OfflineWait = (error, ct) =>
                {
                    offlineWaits++;
                    return Task.CompletedTask;
                },
            };

            string dest = Path.Combine(_dir, "flaky-all.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "flaky-1", "flaky-2", content), options, CancellationToken.None);

            Assert.Equal("flaky-2", used);
            Assert.Equal(2, first.Requests);
            Assert.Equal(2, second.Requests);
            Assert.Equal(1, offlineWaits);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task OfflineWaitsForRecoveryThenRetriesSameSource()
        {
            byte[] content = RandomBytes(1000, 32);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);
            route.Errors.Enqueue(new TimeoutException());

            var waitStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var options = new DownloadOptions
            {
                OfflineWait = async (error, ct) =>
                {
                    waitStarted.TrySetResult(true);
                    await release.Task;
                },
            };

            string dest = Path.Combine(_dir, "recover.bin");
            var downloader = new Downloader(fake, null);
            Task<string> task = downloader.DownloadFileAsync(Item(dest, "u1", content), options, CancellationToken.None);

            await waitStarted.Task;
            Assert.False(task.IsCompleted);
            release.SetResult(true);
            string used = await task;

            Assert.Equal("u1", used);
            Assert.Equal(2, route.Requests);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task PersistentOutageAutoReconnectsUntilSuccess()
        {
            byte[] content = RandomBytes(1000, 33);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("u1", content);
            for (int i = 0; i < 5; i++)
            {
                route.Errors.Enqueue(new TimeoutException());
            }

            int waits = 0;
            var options = new DownloadOptions
            {
                OfflineWait = (error, ct) =>
                {
                    waits++;
                    return Task.CompletedTask;
                },
            };

            string dest = Path.Combine(_dir, "reconnect.bin");
            var downloader = new Downloader(fake, null);
            string used = await downloader.DownloadFileAsync(Item(dest, "u1", content), options, CancellationToken.None);

            Assert.Equal("u1", used);
            Assert.Equal(6, route.Requests);
            Assert.True(waits >= 4);
            Assert.Equal(content, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task SameLengthWrongHashFileIsRedownloadedInBatchRun()
        {
            byte[] expected = RandomBytes(512, 99);
            byte[] corrupt = RandomBytes(512, 100);
            Assert.Equal(expected.Length, corrupt.Length);

            string dest = Path.Combine(_dir, "corrupt-same-size.bin");
            File.WriteAllBytes(dest, corrupt);

            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("https://good.example/f", expected);
            DownloadItem item = Item(dest, "https://good.example/f", expected);
            Assert.False(item.IsValid(true));

            var downloader = new Downloader(fake, null);
            await downloader.RunAsync(new[] { item }, null, CancellationToken.None);

            Assert.Equal(1, route.Requests);
            Assert.Equal(expected, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task BatchSkipsSameLengthHashMismatchWhenVerificationDisabled()
        {
            byte[] expected = RandomBytes(512, 101);
            byte[] corrupt = RandomBytes(512, 102);
            string dest = Path.Combine(_dir, "quick-existing.bin");
            File.WriteAllBytes(dest, corrupt);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route route = fake.Add("https://good.example/quick", expected);
            var options = new DownloadOptions { VerifyExistingContent = false };

            await new Downloader(fake, null).RunAsync(new[]
            {
                Item(dest, "https://good.example/quick", expected),
            }, options, CancellationToken.None);

            Assert.Equal(0, route.Requests);
            Assert.Equal(corrupt, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task DownloadedContentStillVerifiesHashWhenExistingVerificationDisabled()
        {
            byte[] correct = RandomBytes(1000, 103);
            byte[] corrupted = RandomBytes(1000, 104);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route bad = fake.Add("bad-quick-download", corrupted);
            fake.Add("good-quick-download", correct);
            string dest = Path.Combine(_dir, "quick-download.bin");
            var options = new DownloadOptions { VerifyExistingContent = false };

            string used = await new Downloader(fake, null).DownloadFileAsync(
                Item(dest, "bad-quick-download", "good-quick-download", correct), options, CancellationToken.None);

            Assert.Equal("good-quick-download", used);
            Assert.Equal(2, bad.Requests);
            Assert.Equal(correct, File.ReadAllBytes(dest));
        }

        [Fact]
        public async Task OfflineWaitTimeoutNotifiesStateAndThrowsWhenAllSourcesOffline()
        {
            byte[] content = RandomBytes(256, 77);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route bad1 = fake.Add("https://dead1.example/f", content);
            for (int i = 0; i < 3; i++) bad1.Errors.Enqueue(new TimeoutException());
            FakeRangeHttp.Route bad2 = fake.Add("https://dead2.example/f", content);
            for (int i = 0; i < 3; i++) bad2.Errors.Enqueue(new TimeoutException());

            var states = new List<bool>();
            var options = new DownloadOptions
            {
                OfflineWait = (error, ct) => Task.FromException(new TimeoutException("probe timeout")),
                OnOfflineWaitChanged = waiting => states.Add(waiting),
                ReconnectStallLimit = TimeSpan.FromMilliseconds(50),
            };

            string dest = Path.Combine(_dir, "fallback.bin");
            var item = new DownloadItem
            {
                LocalPath = dest,
                Sha1 = MoonLauncher.Core.Game.FileHash.Sha1Hex(content),
                Size = content.Length,
            };
            item.Urls.Add("https://dead1.example/f");
            item.Urls.Add("https://dead2.example/f");

            var downloader = new Downloader(fake, null);
            await Assert.ThrowsAsync<IOException>(() => downloader.DownloadFileAsync(item, options, CancellationToken.None));

            Assert.True(bad1.Requests >= 1);
            Assert.True(bad2.Requests >= 1);
            Assert.True(states[0]);
            Assert.False(states[states.Count - 1]);
        }

        [Fact]
        public async Task FirstBatchFailureSkipsQueuedItemsAndReleasesSlot()
        {
            byte[] content = RandomBytes(1000, 302);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route failing = fake.Add("batch-failure", content);
            failing.Errors.Enqueue(new HttpRequestException("first failure"));
            failing.Errors.Enqueue(new HttpRequestException("first failure"));
            FakeRangeHttp.Route queued = fake.Add("batch-queued", content);
            FakeRangeHttp.Route followUp = fake.Add("batch-follow-up", content);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "batch-failure-threads.json"));
            settings.Set("download.threads", 1);
            var downloader = new Downloader(fake, settings);

            IOException error = await Assert.ThrowsAsync<IOException>(() => downloader.RunAsync(new[]
            {
                Item(Path.Combine(_dir, "batch-failure.bin"), "batch-failure", content),
                Item(Path.Combine(_dir, "batch-queued.bin"), "batch-queued", content),
            }, null, CancellationToken.None));

            Assert.StartsWith(L.Http.AllSourcesFailed, error.Message);
            Assert.Equal(0, queued.Requests);
            await downloader.DownloadFileAsync(
                Item(Path.Combine(_dir, "batch-follow-up.bin"), "batch-follow-up", content), null, CancellationToken.None);
            Assert.Equal(1, followUp.Requests);
        }

        [Fact]
        public async Task ExternalBatchCancellationRemainsOperationCanceled()
        {
            byte[] content = RandomBytes(1000, 303);
            var fake = new FakeRangeHttp();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fake.Add("batch-cancel-active", content).StreamFactory = bytes => new BlockingStream(bytes, started, release);
            FakeRangeHttp.Route queued = fake.Add("batch-cancel-queued", content);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "batch-cancel-threads.json"));
            settings.Set("download.threads", 1);
            var downloader = new Downloader(fake, settings);
            using (var cancellation = new CancellationTokenSource())
            {
                Task batch = downloader.RunAsync(new[]
                {
                    Item(Path.Combine(_dir, "batch-cancel-active.bin"), "batch-cancel-active", content),
                    Item(Path.Combine(_dir, "batch-cancel-queued.bin"), "batch-cancel-queued", content),
                }, null, cancellation.Token);
                await started.Task;

                cancellation.Cancel();
                release.TrySetResult(true);

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => batch);
            }

            Assert.Equal(0, queued.Requests);
        }

        [Fact]
        public async Task ConcurrentOfflineWaitsNotifyOnceAndSuppressTimerProgress()
        {
            byte[] content = RandomBytes(1000, 301);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route first = fake.Add("offline-first", content);
            first.Errors.Enqueue(new TimeoutException());
            FakeRangeHttp.Route second = fake.Add("offline-second", content);
            second.Errors.Enqueue(new TimeoutException());
            var bothWaiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releases = new[]
            {
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),
            };
            int waiters = 0;
            var states = new List<bool>();
            int progressEvents = 0;
            var options = new DownloadOptions
            {
                OfflineWait = (error, ct) =>
                {
                    int index = Interlocked.Increment(ref waiters) - 1;
                    if (waiters == 2)
                    {
                        bothWaiting.TrySetResult(true);
                    }

                    return releases[index].Task;
                },
                OnOfflineWaitChanged = waiting =>
                {
                    lock (states)
                    {
                        states.Add(waiting);
                    }
                },
            };
            var downloader = new Downloader(fake, null);
            downloader.ProgressChanged += p => Interlocked.Increment(ref progressEvents);

            Task batch = downloader.RunAsync(new[]
            {
                Item(Path.Combine(_dir, "offline-first.bin"), "offline-first", content),
                Item(Path.Combine(_dir, "offline-second.bin"), "offline-second", content),
            }, options, CancellationToken.None);
            await bothWaiting.Task;
            await Task.Delay(850);

            Assert.Equal(0, Volatile.Read(ref progressEvents));
            lock (states)
            {
                Assert.Equal(new[] { true }, states);
            }

            releases[0].TrySetResult(true);
            for (int i = 0; i < 100 && first.Requests < 2; i++)
            {
                await Task.Delay(10);
            }

            Assert.Equal(2, first.Requests);
            lock (states)
            {
                Assert.Equal(new[] { true }, states);
            }

            releases[1].TrySetResult(true);
            await batch;
            lock (states)
            {
                Assert.Equal(new[] { true, false }, states);
            }
        }

        private sealed class BlockingStream : Stream
        {
            private readonly byte[] _data;
            private readonly TaskCompletionSource<bool> _started;
            private readonly TaskCompletionSource<bool> _release;
            private readonly bool _blockInitially;
            private int _position;
            private bool _entered;

            internal BlockingStream(
                byte[] data,
                TaskCompletionSource<bool> started,
                TaskCompletionSource<bool> release,
                bool blockInitially = false)
            {
                _data = data;
                _started = started;
                _release = release;
                _blockInitially = blockInitially;
            }

            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return _data.LongLength; } }
            public override long Position { get { return 0; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                if (_blockInitially && !_entered)
                {
                    _entered = true;
                    _started.TrySetResult(true);
                    await _release.Task;
                }

                if (_position >= _data.Length)
                {
                    _started.TrySetResult(true);
                    await _release.Task;
                    return 0;
                }

                int length = Math.Min(count, _data.Length - _position);
                Array.Copy(_data, _position, buffer, offset, length);
                _position += length;
                return length;
            }
        }

        // 每次读只给一小块并延迟，模拟有数据流动但极慢的连接
        private sealed class SlowStream : Stream
        {
            private readonly byte[] _data;
            private readonly int _chunkBytes;
            private readonly int _delayMilliseconds;
            private int _position;

            public SlowStream(byte[] data, int chunkBytes, int delayMilliseconds)
            {
                _data = data;
                _chunkBytes = chunkBytes;
                _delayMilliseconds = delayMilliseconds;
            }

            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return _data.LongLength; } }
            public override long Position
            {
                get { return _position; }
                set { throw new NotSupportedException(); }
            }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                await Task.Delay(_delayMilliseconds, cancellationToken).ConfigureAwait(false);
                if (_position >= _data.Length)
                {
                    return 0;
                }

                int n = Math.Min(Math.Min(count, _chunkBytes), _data.Length - _position);
                Array.Copy(_data, _position, buffer, offset, n);
                _position += n;
                return n;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                return ReadAsync(buffer, offset, count, CancellationToken.None).Result;
            }

            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }

        private DownloadItem Item(string path, string url, byte[] content)
        {
            return Item(path, new[] { url }, content);
        }

        private DownloadItem Item(string path, string url1, string url2, byte[] content)
        {
            return Item(path, new[] { url1, url2 }, content);
        }

        private static DownloadItem Item(string path, IList<string> urls, byte[] content)
        {
            var item = new DownloadItem
            {
                LocalPath = path,
                Size = content.LongLength,
                Sha1 = Sha1Hex(content),
            };
            foreach (string url in urls)
            {
                item.Urls.Add(url);
            }

            return item;
        }

        private static byte[] RandomBytes(int length, int seed)
        {
            var bytes = new byte[length];
            new Random(seed).NextBytes(bytes);
            return bytes;
        }

        private static string Sha1Hex(byte[] bytes)
        {
            using (var sha1 = System.Security.Cryptography.SHA1.Create())
            {
                return BitConverter.ToString(sha1.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private sealed class FakeRangeHttp : IHttpClient
        {
            internal sealed class Route
            {
                public byte[] Content;
                public bool SupportsRanges = true;
                public string ContentType = "application/octet-stream";
                public Func<byte[], Stream> StreamFactory;
                public Func<long, long, Exception> ErrorForRange;
                public long? ReportedTotalOverride;
                public readonly Queue<Exception> Errors = new Queue<Exception>();
                public int Requests;
                public readonly List<long> RangeFroms = new List<long>();
                public readonly List<long> RangeTos = new List<long>();
            }

            private readonly Dictionary<string, Route> _routes = new Dictionary<string, Route>(StringComparer.OrdinalIgnoreCase);

            public IDictionary<string, Route> Routes { get { return _routes; } }

            public Route Add(string url, byte[] content)
            {
                var route = new Route { Content = content };
                _routes[url] = route;
                return route;
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                Route route;
                if (!_routes.TryGetValue(url, out route))
                {
                    return Task.FromException<RangeStreamResult>(new HttpRequestException("no fake route for " + url));
                }

                route.Requests++;
                route.RangeFroms.Add(from);
                route.RangeTos.Add(to);

                if (route.Errors.Count > 0)
                {
                    return Task.FromException<RangeStreamResult>(route.Errors.Dequeue());
                }

                if (route.ErrorForRange != null)
                {
                    Exception rangeError = route.ErrorForRange(from, to);
                    if (rangeError != null)
                    {
                        return Task.FromException<RangeStreamResult>(rangeError);
                    }
                }

                byte[] content = route.Content;
                long total = route.ReportedTotalOverride ?? content.LongLength;
                if (!route.SupportsRanges)
                {
                    return Task.FromResult(new RangeStreamResult(new MemoryStream(content), 200, total, false, route.ContentType));
                }

                if (from >= total)
                {
                    return Task.FromResult(new RangeStreamResult(null, 416, total, true, route.ContentType));
                }

                long end = to < 0 || to >= total ? total - 1 : to;
                var slice = new byte[end - from + 1];
                Array.Copy(content, from, slice, 0, slice.Length);
                Stream stream = route.StreamFactory == null ? (Stream)new MemoryStream(slice) : route.StreamFactory(slice);
                return Task.FromResult(new RangeStreamResult(stream, 206, total, true, route.ContentType));
            }

            public Task<JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }
    }
}
