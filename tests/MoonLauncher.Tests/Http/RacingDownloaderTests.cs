using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class RacingDownloaderTests : IDisposable
    {
        private readonly string _dir;

        public RacingDownloaderTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-racing-" + Guid.NewGuid().ToString("N"));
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
        public async Task FallsToNextSourceWhenFirstFailsFast()
        {
            byte[] content = { 1, 2, 3 };
            var downloader = new RacingDownloader((url, ct) =>
            {
                if (url == "bad")
                {
                    throw new System.Net.Http.HttpRequestException("boom");
                }

                return Task.FromResult<Stream>(new MemoryStream(content));
            });

            string dest = Path.Combine(_dir, "a.bin");
            await downloader.DownloadAsync(new[] { "bad", "good" }, dest, null, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.False(File.Exists(dest + ".mltmp"));
        }


        [Fact]
        public async Task SpeedLimitThrottlesDownloads()
        {
            byte[] content = new byte[128 * 1024];
            var downloader = new RacingDownloader(
                (url, ct) => Task.FromResult<Stream>(new MemoryStream(content)),
                () => 1024 * 1024);
            string dest = Path.Combine(_dir, "limited.bin");
            var watch = Stopwatch.StartNew();

            await downloader.DownloadAsync(new[] { "ok" }, dest, null, CancellationToken.None);
            watch.Stop();

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.True(watch.ElapsedMilliseconds >= 80, "elapsed " + watch.ElapsedMilliseconds);
        }

        [Fact]
        public async Task StaggersToNextSourceWhenFirstHangs()
        {
            byte[] content = { 9, 8, 7 };
            var slowCancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var downloader = new RacingDownloader(async (url, ct) =>
            {
                if (url == "slow")
                {
                    try
                    {
                        await Task.Delay(30000, ct);
                    }
                    catch (OperationCanceledException)
                    {
                        slowCancelled.TrySetResult(true);
                        throw;
                    }
                }

                return new MemoryStream(content);
            });

            string dest = Path.Combine(_dir, "b.bin");
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            await downloader.DownloadAsync(new[] { "slow", "fast" }, dest, null, CancellationToken.None);
            stopwatch.Stop();

            Assert.True(stopwatch.ElapsedMilliseconds >= 400, "next source was not staggered in");
            Assert.True(stopwatch.ElapsedMilliseconds < 2000, "stagger delay took too long");
            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.True(await Task.WhenAny(slowCancelled.Task, Task.Delay(2000)) == slowCancelled.Task, "losing source was not cancelled");
        }

        [Fact]
        public async Task WinnerDoesNotBlockOnUnresponsiveLoser()
        {
            byte[] content = { 5, 6, 7 };
            var stuck = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
            var downloader = new RacingDownloader((url, ct) =>
            {
                if (url == "stuck")
                {
                    return stuck.Task;
                }

                return Task.FromResult<Stream>(new MemoryStream(content));
            });

            string dest = Path.Combine(_dir, "nonblocking.bin");
            var stopwatch = Stopwatch.StartNew();
            await downloader.DownloadAsync(new[] { "stuck", "fast" }, dest, null, CancellationToken.None);
            stopwatch.Stop();

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.True(stopwatch.ElapsedMilliseconds < 1500, "elapsed " + stopwatch.ElapsedMilliseconds);
            stuck.TrySetResult(new MemoryStream(content));
        }

        [Fact]
        public async Task ThrowsLocalizedErrorWhenAllSourcesFail()
        {
            var downloader = new RacingDownloader((url, ct) =>
            {
                throw new System.Net.Http.HttpRequestException("down: " + url);
            });

            string dest = Path.Combine(_dir, "c.bin");
            var error = await Assert.ThrowsAsync<IOException>(() =>
                downloader.DownloadAsync(new[] { "u1", "u2" }, dest, null, CancellationToken.None));

            Assert.StartsWith(L.Http.AllSourcesFailed, error.Message);
            Assert.False(File.Exists(dest));
        }

        [Fact]
        public async Task ReportsProgressAndMovesFileIntoPlace()
        {
            var content = new byte[200000];
            new Random(42).NextBytes(content);
            var reported = new System.Collections.Generic.List<long>();
            var progress = new SynchronousProgress<long>(value =>
            {
                lock (reported)
                {
                    reported.Add(value);
                }
            });

            var downloader = new RacingDownloader((url, ct) =>
                Task.FromResult<Stream>(new MemoryStream(content)));

            string dest = Path.Combine(_dir, "sub", "d.bin");
            await downloader.DownloadAsync(new[] { "only" }, dest, progress, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.True(reported.Count > 0);
            Assert.Equal(content.Length, reported[reported.Count - 1]);
            Assert.False(File.Exists(dest + ".mltmp"));
        }

        [Fact]
        public async Task CancellationAbortsDownloadAndCleansTempFile()
        {
            var content = new byte[1000000];
            using (var cts = new CancellationTokenSource())
            {
                var progress = new SynchronousProgress<long>(value => cts.Cancel());

                var downloader = new RacingDownloader((url, ct) =>
                    Task.FromResult<Stream>(new MemoryStream(content)));

                string dest = Path.Combine(_dir, "e.bin");
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    downloader.DownloadAsync(new[] { "only" }, dest, progress, cts.Token));

                Assert.False(File.Exists(dest));
                Assert.False(File.Exists(dest + ".mltmp"));
            }
        }

        [Fact]
        public async Task StalledResponseBodyFallsBackToNextCandidate()
        {
            byte[] goodBytes = { 10, 20, 30, 40 };
            var stalled = new HangingBodyStream();
            var downloader = new RacingDownloader((url, ct) =>
            {
                if (url == "stalled")
                {
                    return Task.FromResult<Stream>(stalled);
                }

                return Task.FromResult<Stream>(new MemoryStream(goodBytes));
            })
            {
                StallTimeout = TimeSpan.FromMilliseconds(150),
            };

            string dest = Path.Combine(_dir, "manifest.json");
            await downloader.DownloadAsync(new[] { "stalled", "healthy" }, dest, null, CancellationToken.None);

            Assert.Equal(goodBytes, File.ReadAllBytes(dest));
            Assert.Same(stalled.CancellationObserved, await Task.WhenAny(stalled.CancellationObserved, Task.Delay(2000)));
        }

        private sealed class HangingBodyStream : Stream
        {
            private readonly TaskCompletionSource<bool> _cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task CancellationObserved { get { return _cancelled.Task; } }

            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                try
                {
                    await Task.Delay(30000, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    _cancelled.TrySetResult(true);
                    throw;
                }

                return 0;
            }
        }

        private sealed class SynchronousProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;

            public SynchronousProgress(Action<T> handler)
            {
                _handler = handler;
            }

            public void Report(T value)
            {
                _handler(value);
            }
        }

        [Fact]
        public async Task EmptySourceListIsRejected()
        {
            var downloader = new RacingDownloader((url, ct) => Task.FromResult<Stream>(new MemoryStream()));

            await Assert.ThrowsAsync<ArgumentException>(() =>
                downloader.DownloadAsync(new string[0], Path.Combine(_dir, "f.bin"), null, CancellationToken.None));
        }
    }
}
