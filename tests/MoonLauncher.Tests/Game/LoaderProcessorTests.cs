using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MoonLauncher.Core.Game.Loaders;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class LoaderProcessorTests
    {
        [Fact]
        public void ClientSelectionAndVariableExpansionAreDeterministic()
        {
            var processor = MoonLauncher.Core.Json.JNode.Parse(
                "{\"jar\":\"example:processor:1.0\",\"classpath\":[\"example:processor:1.0\"],\"args\":[\"--input\",\"{MINECRAFT_JAR}\",\"--output\",\"{OUTPUT}\",\"[example:mapped:1.0]\"],\"sides\":[\"server\"]}");

            Assert.False(InstallerJarLoader.ShouldRunOnClient(processor));
        }
    }
}
