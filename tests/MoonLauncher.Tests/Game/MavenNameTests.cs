using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class MavenNameTests
    {
        [Fact]
        public void ParsesCoordinatesWithoutClassifier()
        {
            var maven = MavenName.Parse("com.example:core:1.0");

            Assert.Equal("com.example", maven.Group);
            Assert.Equal("core", maven.Artifact);
            Assert.Equal("1.0", maven.Version);
            Assert.Null(maven.Classifier);
            Assert.Equal("jar", maven.Extension);
            Assert.Equal("com/example/core/1.0/core-1.0.jar", maven.RelativePath);
        }

        [Fact]
        public void ParsesClassifierAndExtensionOverride()
        {
            var maven = MavenName.Parse("org.lwjgl:lwjgl:3.3.1:natives-windows@zip");

            Assert.Equal("natives-windows", maven.Classifier);
            Assert.Equal("zip", maven.Extension);
            Assert.Equal("org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1-natives-windows.zip", maven.RelativePath);
        }

        [Fact]
        public void RejectsMalformedNames()
        {
            Assert.Null(MavenName.Parse(null));
            Assert.Null(MavenName.Parse("com.example:only-two"));
        }

        [Fact]
        public void IdentityKeyIgnoresVersion()
        {
            var a = MavenName.Parse("g:a:1.0");
            var b = MavenName.Parse("g:a:2.0");

            Assert.Equal(a.IdentityKey, b.IdentityKey);
        }
    }
}
