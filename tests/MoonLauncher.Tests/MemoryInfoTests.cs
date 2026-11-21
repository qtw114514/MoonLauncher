using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Platform
{
    public class MemoryInfoTests
    {
        [Fact]
        public void TotalPhysicalMemoryIsReadable()
        {
            Assert.True(MemoryInfo.TotalPhysicalBytes > 0);
        }

        [Fact]
        public void AvailableMemoryDoesNotExceedTotal()
        {
            long total = MemoryInfo.TotalPhysicalBytes;
            long available = MemoryInfo.AvailablePhysicalBytes;

            Assert.True(available >= 0);
            Assert.True(available <= total);
        }
    }
}
