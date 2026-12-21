using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WidgetPlacementManifestTests
    {
        [Theory]
        [InlineData("l0")]
        [InlineData("l1")]
        public void DefaultsApplyWhenPlacementOmitted(string kind)
        {
            L0PluginManifest manifest = L0ManifestParser.ParseDeclarative(Wrap(kind, "{\"type\":\"widget\",\"id\":\"w\",\"slot\":\"home.right\"}"));
            var widget = Assert.IsType<L0WidgetPrimitive>(Assert.Single(manifest.Primitives));
            Assert.Equal("auto", widget.Contribution.Position);
            Assert.Equal(0, widget.Contribution.Width);
            Assert.Equal(0, widget.Contribution.Height);
        }

        [Theory]
        [InlineData("l0")]
        [InlineData("l1")]
        public void ExplicitPositionsAndSizeBoundariesParse(string kind)
        {
            string[] positions = { "auto", "top-left", "top-right", "bottom-left", "bottom-right" };
            foreach (string position in positions)
            {
                string json = "{\"type\":\"widget\",\"id\":\"w\",\"position\":\"" + position + "\",\"width\":0,\"height\":0}";
                L0PluginManifest manifest = L0ManifestParser.ParseDeclarative(Wrap(kind, json));
                var widget = Assert.IsType<L0WidgetPrimitive>(Assert.Single(manifest.Primitives));
                Assert.NotNull(widget.Contribution);
                Assert.Equal("home.right", widget.Contribution.Slot);
                Assert.Equal(position, widget.Contribution.Position);
                Assert.Equal(0, widget.Contribution.Width);
                Assert.Equal(0, widget.Contribution.Height);
            }

            string maxJson = "{\"type\":\"widget\",\"id\":\"w\",\"width\":1200,\"height\":900}";
            L0PluginManifest maxManifest = L0ManifestParser.ParseDeclarative(Wrap(kind, maxJson));
            var maxWidget = Assert.IsType<L0WidgetPrimitive>(Assert.Single(maxManifest.Primitives));
            Assert.Equal(1200, maxWidget.Contribution.Width);
            Assert.Equal(900, maxWidget.Contribution.Height);
        }

        [Fact]
        public void PlacementAloneTriggersContributionWhilePlainWidgetHasNone()
        {
            L0PluginManifest onlyHeight = L0ManifestParser.ParseDeclarative(Wrap("l0", "{\"type\":\"widget\",\"id\":\"w\",\"height\":300}"));
            Assert.Equal(300, Assert.IsType<L0WidgetPrimitive>(Assert.Single(onlyHeight.Primitives)).Contribution.Height);

            L0PluginManifest onlyWidth = L0ManifestParser.ParseDeclarative(Wrap("l0", "{\"type\":\"widget\",\"id\":\"w\",\"width\":400}"));
            Assert.Equal(400, Assert.IsType<L0WidgetPrimitive>(Assert.Single(onlyWidth.Primitives)).Contribution.Width);

            L0PluginManifest plain = L0ManifestParser.ParseDeclarative(Wrap("l0", "{\"type\":\"widget\",\"id\":\"w\"}"));
            Assert.Null(Assert.IsType<L0WidgetPrimitive>(Assert.Single(plain.Primitives)).Contribution);
        }

        [Theory]
        [InlineData("\"position\":\"center\"")]
        [InlineData("\"position\":\"TOP-LEFT\"")]
        [InlineData("\"width\":-1")]
        [InlineData("\"height\":-1")]
        [InlineData("\"width\":1201")]
        [InlineData("\"height\":901")]
        [InlineData("\"width\":10.5")]
        [InlineData("\"height\":\"100\"")]
        public void InvalidPlacementThrows(string field)
        {
            string widget = "{\"type\":\"widget\",\"id\":\"w\"," + field + "}";
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.ParseDeclarative(Wrap("l0", widget)));
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.ParseDeclarative(Wrap("l1", widget)));
        }

        [Fact]
        public void UnknownFieldStillRejected()
        {
            string widget = "{\"type\":\"widget\",\"id\":\"w\",\"position\":\"auto\",\"size\":100}";
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.ParseDeclarative(Wrap("l0", widget)));
        }

        [Fact]
        public void SnapshotCopyClonesPlacementFields()
        {
            var source = new WidgetContributionDefinition { Slot = "home.right", Position = "bottom-right", Width = 320, Height = 240 };
            WidgetContributionDefinition copy = WidgetContributionSnapshot.Copy(source, null);
            Assert.Equal("bottom-right", copy.Position);
            Assert.Equal(320, copy.Width);
            Assert.Equal(240, copy.Height);

            source.Position = null;
            Assert.Equal("auto", WidgetContributionSnapshot.Copy(source, null).Position);
        }

        private static string Wrap(string kind, string widget)
        {
            return "{\"schema\":1,\"id\":\"demo-plugin\",\"version\":\"1.0.0\",\"kind\":\"" + kind + "\",\"primitives\":[" + widget + "]}";
        }
    }
}
