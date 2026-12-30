using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class LaunchOutputSafetyTests
    {
        [Fact]
        public void WriteOutputLineAfterWriterDisposedDoesNotThrowAndStillNotifiesSubscriber()
        {
            using (var process = new Process())
            {
                var running = new RunningGame(process, Task.FromResult(0), DateTime.Now, "unused.log");
                int notifications = 0;
                running.OutputLine += _ => notifications++;

                var writer = new StreamWriter(new MemoryStream(), new UTF8Encoding(false));
                writer.Dispose();

                LaunchService.WriteOutputLine(writer, running, "tail line");
                Assert.Equal(1, notifications);
            }
        }

        [Fact]
        public void WriteOutputLineIsolatesThrowingSubscriberAndKeepsWriting()
        {
            using (var process = new Process())
            using (var stream = new MemoryStream())
            {
                var running = new RunningGame(process, Task.FromResult(0), DateTime.Now, "unused.log");
                running.OutputLine += _ => throw new InvalidOperationException("subscriber failure");

                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    LaunchService.WriteOutputLine(writer, running, "first");
                    LaunchService.WriteOutputLine(writer, running, "second");
                    writer.Flush();
                }

                string written = Encoding.UTF8.GetString(stream.ToArray());
                Assert.Contains("first", written);
                Assert.Contains("second", written);
            }
        }
    }
}
