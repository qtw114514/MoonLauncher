using System;
using System.Threading.Tasks;
using MoonLauncher.Core.Logging;
using MoonLauncher.ViewModels;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class AsyncRelayCommandTests
    {
        [Fact]
        public async Task ExecuteLogsExceptionAndRestoresCanExecute()
        {
            string marker = "command-" + Guid.NewGuid().ToString("N");
            var logged = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<string> onWritten = line =>
            {
                if (line.Contains(marker))
                {
                    logged.TrySetResult(line);
                }
            };
            Log.Written += onWritten;
            try
            {
                var command = new AsyncRelayCommand(async () =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException(marker);
                }, null);

                command.Execute(null);
                Task<string> timeout = Task.Delay(5000).ContinueWith(_ => (string)null);
                string entry = await (await Task.WhenAny(logged.Task, timeout)) ;

                Assert.NotNull(entry);
                Assert.Contains("async command failed", entry);
                for (int i = 0; i < 50 && command.IsRunning; i++)
                {
                    await Task.Delay(20);
                }

                Assert.False(command.IsRunning);
                Assert.True(command.CanExecute(null));
            }
            finally
            {
                Log.Written -= onWritten;
            }
        }
    }
}
