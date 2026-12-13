using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    [Collection("MirrorHealth")]
    public class SourceRacerTests : IDisposable
    {
        public SourceRacerTests()
        {
            MirrorRules.ResetFailureCounts();
        }

        public void Dispose()
        {
            MirrorRules.ResetFailureCounts();
        }

        [Fact]
        public async Task FastPrimaryReturnsWithoutCallingBackup()
        {
            var called = new List<string>();
            string result = await SourceRacer.RaceAsync(
                new[] { "https://fast.test/a", "https://backup.test/a" },
                (url, ct) =>
                {
                    lock (called)
                    {
                        called.Add(url);
                    }

                    return Task.FromResult("ok:" + url);
                },
                CancellationToken.None,
                staggerMs: 500,
                sourceTimeoutMs: 5000);

            Assert.Equal("ok:https://fast.test/a", result);
            Assert.Equal(new[] { "https://fast.test/a" }, called);
        }

        [Fact]
        public async Task SlowPrimaryTriggersStaggeredBackupAndCancelsSlow()
        {
            var slowCancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stopwatch = Stopwatch.StartNew();
            string result = await SourceRacer.RaceAsync(
                new[] { "https://slow.test/a", "https://fast.test/a" },
                async (url, ct) =>
                {
                    if (url.IndexOf("slow.test", StringComparison.Ordinal) >= 0)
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

                    return "winner";
                },
                CancellationToken.None,
                staggerMs: 120,
                sourceTimeoutMs: 5000);
            stopwatch.Stop();

            Assert.Equal("winner", result);
            Assert.True(stopwatch.ElapsedMilliseconds >= 100);
            Assert.True(stopwatch.ElapsedMilliseconds < 2000);
            Assert.Same(slowCancelled.Task, await Task.WhenAny(slowCancelled.Task, Task.Delay(2000)));
        }

        [Fact]
        public async Task FastFailureImmediatelyTriesBackupWithoutWaitingStagger()
        {
            var stopwatch = Stopwatch.StartNew();
            string result = await SourceRacer.RaceAsync(
                new[] { "https://bad.test/a", "https://good.test/a" },
                (url, ct) =>
                {
                    if (url.IndexOf("bad.test", StringComparison.Ordinal) >= 0)
                    {
                        return Task.FromException<string>(new HttpRequestException("down"));
                    }

                    return Task.FromResult("from-good");
                },
                CancellationToken.None,
                staggerMs: 5000,
                sourceTimeoutMs: 5000);
            stopwatch.Stop();

            Assert.Equal("from-good", result);
            Assert.True(stopwatch.ElapsedMilliseconds < 1500);
        }

        [Fact]
        public async Task WinnerDoesNotWaitForUnresponsiveLoser()
        {
            var stuck = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stopwatch = Stopwatch.StartNew();
            string result = await SourceRacer.RaceAsync(
                new[] { "https://stuck.test/a", "https://fast.test/a" },
                (url, ct) => url.IndexOf("stuck.test", StringComparison.Ordinal) >= 0
                    ? stuck.Task
                    : Task.FromResult("fast"),
                CancellationToken.None,
                staggerMs: 80,
                sourceTimeoutMs: 5000);
            stopwatch.Stop();

            Assert.Equal("fast", result);
            Assert.True(stopwatch.ElapsedMilliseconds < 1000);
            stuck.TrySetResult("late");
        }

        [Fact]
        public async Task ValidatorRejectsBadPayloadAndFallsBack()
        {
            var fake = new MoonLauncher.Tests.Game.FakeHttpClient();
            fake.Texts["https://bad.test/data"] = "invalid";
            fake.Texts["https://good.test/data"] = "valid-payload";

            string result = await SourceRacer.GetStringAsync(
                fake,
                new[] { "https://bad.test/data", "https://good.test/data" },
                CancellationToken.None,
                text => text == "valid-payload",
                staggerMs: 500,
                sourceTimeoutMs: 5000);

            Assert.Equal("valid-payload", result);
        }

        [Fact]
        public async Task AllSourcesFailingThrowsLastError()
        {
            await Assert.ThrowsAsync<IOException>(() =>
                SourceRacer.RaceAsync<string>(
                    new[] { "https://a.test/1", "https://b.test/1" },
                    (url, ct) => Task.FromException<string>(new IOException("down: " + url)),
                    CancellationToken.None,
                    staggerMs: 50,
                    sourceTimeoutMs: 5000));
        }

        [Fact]
        public async Task UserCancellationPropagatesOperationCanceled()
        {
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    SourceRacer.RaceAsync(
                        new[] { "https://a.test/1", "https://b.test/1" },
                        async (url, ct) =>
                        {
                            await Task.Delay(5000, ct);
                            return "x";
                        },
                        cts.Token,
                        staggerMs: 50,
                        sourceTimeoutMs: 5000));
            }
        }
    }
}
