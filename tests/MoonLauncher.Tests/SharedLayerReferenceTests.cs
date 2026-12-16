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

        private static string[] ReferencedAssemblies(string assemblyName)
        {
            var directory = Path.GetDirectoryName(typeof(SharedLayerReferenceTests).Assembly.Location);
            var assembly = Assembly.LoadFrom(Path.Combine(directory, assemblyName + ".dll"));

            return assembly.GetReferencedAssemblies().Select(name => name.Name).ToArray();
        }
    }
}
