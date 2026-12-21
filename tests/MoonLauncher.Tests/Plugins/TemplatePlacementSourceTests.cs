using System;
using System.IO;
using System.Linq;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class TemplatePlacementSourceTests
    {
        [Fact]
        public void TrackedL0PackageTemplateParsesWithQuadrantPlacement()
        {
            string path = Path.Combine(FindRepoRoot(), "plugins", "l0-widget-template", "package", "manifest.json");
            var manifest = L0ManifestParser.Parse(File.ReadAllText(path));
            var widget = Assert.IsType<MoonLauncher.Plugins.Manifests.L0WidgetPrimitive>(Assert.Single(manifest.Primitives));
            Assert.NotNull(widget.Contribution);
            Assert.Equal("home.right", widget.Contribution.Slot);
            Assert.Equal("bottom-left", widget.Contribution.Position);
            Assert.Equal(0, widget.Contribution.Width);
            Assert.Equal(200, widget.Contribution.Height);
            Assert.NotNull(widget.Contribution.Layout);
        }

        [Fact]
        public void TrackedL1PackageTemplateParsesWithQuadrantPlacement()
        {
            string path = Path.Combine(FindRepoRoot(), "plugins", "l1-widget-template", "package", "manifest.json");
            var manifest = L1ManifestParser.Parse(File.ReadAllText(path));
            var widget = Assert.Single(manifest.Widgets);
            Assert.NotNull(widget.Contribution);
            Assert.Equal("home.right", widget.Contribution.Slot);
            Assert.Equal("bottom-right", widget.Contribution.Position);
            Assert.Equal(0, widget.Contribution.Width);
            Assert.Equal(240, widget.Contribution.Height);
            Assert.NotNull(widget.Contribution.Layout);
        }

        private static string FindRepoRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "MoonLauncher.sln")))
                {
                    return directory.FullName;
                }
                directory = directory.Parent;
            }
            throw new DirectoryNotFoundException("repository root not found");
        }
    }
}
