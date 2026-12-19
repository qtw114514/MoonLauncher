using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace MoonLauncher.Tests
{
    public class SharedLayerReferenceTests
    {
        [Theory]
        [InlineData("MoonLauncher.Abstractions")]
        [InlineData("MoonLauncher.Core")]
        [InlineData("MoonLauncher.ViewModels")]
        [InlineData("MoonLauncher.Plugins")]
        public void ReferencesNetStandard(string assemblyName)
        {
            Assert.Contains("netstandard", ReferencedAssemblies(assemblyName));
        }

        [Theory]
        [InlineData("MoonLauncher.Abstractions")]
        [InlineData("MoonLauncher.Core")]
        [InlineData("MoonLauncher.ViewModels")]
        [InlineData("MoonLauncher.Plugins")]
        public void AvoidsUiFrameworks(string assemblyName)
        {
            var referenced = ReferencedAssemblies(assemblyName);

            Assert.DoesNotContain(referenced, name => name.StartsWith("Presentation", StringComparison.Ordinal));
            Assert.DoesNotContain(referenced, name => name.StartsWith("Avalonia", StringComparison.Ordinal));
            Assert.DoesNotContain(referenced, name => name.StartsWith("Terminal.Gui", StringComparison.Ordinal));
            Assert.DoesNotContain(referenced, name => name == "WindowsBase");
        }

        [Theory]
        [InlineData("MoonLauncher.Tui", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core", "MoonLauncher.ViewModels", "MoonLauncher.Plugins" })]
        [InlineData("MoonLauncher.Avalonia", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core", "MoonLauncher.ViewModels", "MoonLauncher.Plugins", "MoonLauncher.Tui" })]
        public void UiProjectReferencesRespectWhitelist(string projectName, string[] allowedProjectRefs)
        {
            var dir = new DirectoryInfo(Path.GetDirectoryName(typeof(SharedLayerReferenceTests).Assembly.Location));
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MoonLauncher.sln")))
            {
                dir = dir.Parent;
            }

            Assert.NotNull(dir);
            var csprojPath = Path.Combine(dir.FullName, "src", projectName, projectName + ".csproj");
            var doc = System.Xml.Linq.XDocument.Load(csprojPath);
            foreach (var element in doc.Descendants("ProjectReference"))
            {
                var include = (string)element.Attribute("Include");
                var reference = Path.GetFileNameWithoutExtension(include.Replace('\\', '/'));
                Assert.Contains(reference, allowedProjectRefs);
            }
        }

        private static string[] ReferencedAssemblies(string assemblyName)
        {
            var directory = Path.GetDirectoryName(typeof(SharedLayerReferenceTests).Assembly.Location);
            var assembly = Assembly.LoadFrom(Path.Combine(directory, assemblyName + ".dll"));

            return assembly.GetReferencedAssemblies().Select(name => name.Name).ToArray();
        }
    }
}
