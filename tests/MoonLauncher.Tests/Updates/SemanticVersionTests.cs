using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class SemanticVersionTests
    {
        [Theory]
        [InlineData("1.0.0-alpha", "1.0.0")]
        [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
        [InlineData("1.0.0-9", "1.0.0-10")]
        [InlineData("1.0.0-rc.1", "1.0.0")]
        [InlineData("0.9.9", "0.10.0")]
        [InlineData("1.0.0+one", "2.0.0")]
        public void PrecedenceFollowsSemVer(string lower, string higher)
        {
            Assert.True(SemanticVersion.Parse(lower) < SemanticVersion.Parse(higher));
            Assert.True(SemanticVersion.Parse(higher) > SemanticVersion.Parse(lower));
        }

        [Theory]
        [InlineData("1.0")]
        [InlineData("v1.0.0")]
        [InlineData("01.0.0")]
        [InlineData("1.0.0-01")]
        [InlineData("1.0.0-")]
        [InlineData("1.0.0+")]
        public void InvalidVersionsAreRejected(string value)
        {
            Assert.False(SemanticVersion.TryParse(value, out _));
        }

        [Fact]
        public void BuildMetadataDoesNotChangePrecedence()
        {
            Assert.Equal(0, SemanticVersion.Parse("1.0.0+one").CompareTo(SemanticVersion.Parse("1.0.0+two")));
        }
    }
}
