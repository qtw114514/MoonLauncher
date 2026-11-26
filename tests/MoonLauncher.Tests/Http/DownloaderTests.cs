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
            // 1 次探测 + 2 个分段（5 MiB 剩余 / 2 MiB 粒度 = 2 段）
            Assert.Equal(3, route.Requests);
            Assert.Contains(2621439, route.RangeTos);
            Assert.Contains(2621440, route.RangeFroms);
            Assert.False(File.Exists(dest + ".mltmp"));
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
            string badPath = Path.Combine(_dir, "batch-b.bin");
            var items = new List<DownloadItem>
            {
                Item(goodPath, "ok", content),
                Item(Path.Combine(_dir, "BATCH-A.BIN"), "ok2", content),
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
        public async Task SlowSourceIsAbandonedForFasterSource()
        {
            byte[] content = RandomBytes(512 * 1024, 20);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route slow = fake.Add("slow", content);
            slow.StreamFactory = bytes => new SlowStream(bytes, 4096, 50);
            fake.Add("fast", content);

            string dest = Path.Combine(_dir, "slow.bin");
            var downloader = new Downloader(fake, null, TimeSpan.FromMilliseconds(300), 256 * 1024);
            string used = await downloader.DownloadFileAsync(Item(dest, "slow", "fast", content), null, CancellationToken.None);

            Assert.Equal("fast", used);
            Assert.Equal(2, slow.Requests);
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
        public async Task OfflineRetriesAreBoundedThenSwitchSource()
        {
            byte[] content = RandomBytes(1000, 31);
            var fake = new FakeRangeHttp();
            FakeRangeHttp.Route flaky = fake.Add("flaky", content);
            flaky.Errors.Enqueue(new TimeoutException());
            flaky.Errors.Enqueue(new TimeoutException());
            fake.Add("good", content);

            int offlineWaits = 0;
            var options = new DownloadOptions
            {
                // 探测秒通（网络本来就通），但源一直失败：重试必须收敛后换源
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
            Assert.Equal(2, flaky.Requests);
            Assert.Equal(2, offlineWaits);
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
                public readonly Queue<Exception> Errors = new Queue<Exception>();
                public int Requests;
                public readonly List<long> RangeFroms = new List<long>();
                public readonly List<long> RangeTos = new List<long>();
            }

            private readonly Dictionary<string, Route> _routes = new Dictionary<string, Route>(StringComparer.OrdinalIgnoreCase);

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

                byte[] content = route.Content;
                long total = content.LongLength;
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
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
        }
    }
}
