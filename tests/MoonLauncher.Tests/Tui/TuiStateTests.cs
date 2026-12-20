using MoonLauncher.Tui;
using MoonLauncher.Tui.Themes;
using Xunit;

namespace MoonLauncher.Tests.Tui
{
    public sealed class TuiStateTests
    {
        [Theory]
        [InlineData(-1, 3, -1)]
        [InlineData(0, 0, -1)]
        [InlineData(2, 2, 1)]
        [InlineData(1, 3, 1)]
        public void ListSelectionPreservesNoSelectionAndClampsOnlyValidRequests(int requested, int count, int expected)
        {
            Assert.Equal(expected, TuiComponents.NormalizeListSelection(requested, count));
        }

        [Fact]
        public void DeferredRequestsRemainQueuedInOrderUntilTaken()
        {
            var queue = new DeferredRequestQueue<string>();
            queue.Enqueue("add-account");
            queue.Enqueue("tasks");

            Assert.Equal(2, queue.Count);
            Assert.True(queue.TryDequeue(out string first));
            Assert.Equal("add-account", first);
            Assert.True(queue.TryDequeue(out string second));
            Assert.Equal("tasks", second);
            Assert.False(queue.TryDequeue(out _));
            Assert.Equal(0, queue.Count);
        }

        [Fact]
        public void DeferredRequestsCanBeCleared()
        {
            var queue = new DeferredRequestQueue<int>();
            queue.Enqueue(1);
            queue.Enqueue(2);

            queue.Clear();

            Assert.False(queue.TryDequeue(out _));
            Assert.Equal(0, queue.Count);
        }
    }
}
