using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Xunit;

namespace MoonLauncher.Tests
{
    public class SharedLayerReferenceTests
    {
        private static readonly string[] ForbiddenSharedNamespaces =
        {
            "System.Text.Json",
            "PresentationCore",
            "PresentationFramework",
            "WindowsBase",
            "Avalonia",
            "Terminal.Gui",
        };

        private static readonly string[] ForbiddenSharedTypeNames =
        {
            "System.Span`1",
            "System.ReadOnlySpan`1",
            "System.Memory`1",
            "System.ReadOnlyMemory`1",
            "System.Threading.Tasks.ValueTask",
            "System.Threading.Tasks.ValueTask`1",
            "System.Collections.Generic.IAsyncEnumerable`1",
        };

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
        public void AvoidsUiFrameworksAndForbiddenLibraries(string assemblyName)
        {
            string[] referenced = ReferencedAssemblies(assemblyName);

            Assert.DoesNotContain(referenced, name => name.StartsWith("Presentation", StringComparison.Ordinal));
            Assert.DoesNotContain(referenced, name => name.StartsWith("Avalonia", StringComparison.Ordinal));
            Assert.DoesNotContain(referenced, name => name.StartsWith("Terminal.Gui", StringComparison.Ordinal));
            Assert.DoesNotContain(referenced, name => name == "WindowsBase");
            Assert.DoesNotContain(referenced, name => name.StartsWith("System.Text.Json", StringComparison.Ordinal));
            Assert.DoesNotContain(referenced, name => name == "System.Memory");
            Assert.DoesNotContain(referenced, name => name == "System.Buffers");
            Assert.DoesNotContain(referenced, name => name == "System.Threading.Tasks.Extensions");
        }

        [Theory]
        [InlineData("MoonLauncher.Abstractions")]
        [InlineData("MoonLauncher.Core")]
        [InlineData("MoonLauncher.ViewModels")]
        [InlineData("MoonLauncher.Plugins")]
        public void SharedLayerAvoidsForbiddenTypesInSignatures(string assemblyName)
        {
            Assembly assembly = LoadAssembly(assemblyName);
            foreach (Type type in assembly.GetTypes())
            {
                CheckTypeNotForbidden(type.BaseType);
                foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    CheckTypeNotForbidden(field.FieldType);
                }

                foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    CheckTypeNotForbidden(method.ReturnType);
                    foreach (ParameterInfo parameter in method.GetParameters())
                    {
                        CheckTypeNotForbidden(parameter.ParameterType);
                    }
                }
            }
        }

        [Theory]
        [InlineData("MoonLauncher.Abstractions", new string[0])]
        [InlineData("MoonLauncher.Core", new[] { "MoonLauncher.Abstractions" })]
        [InlineData("MoonLauncher.ViewModels", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core" })]
        [InlineData("MoonLauncher.Plugins", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core" })]
        [InlineData("SampleWidgetPlugin", new[] { "MoonLauncher.Abstractions" })]
        public void LoadedSharedAssembliesRespectOneWayDependencies(string assemblyName, string[] allowedMoonLauncherRefs)
        {
            string[] referenced = ReferencedAssemblies(assemblyName)
                .Where(name => name.StartsWith("MoonLauncher.", StringComparison.Ordinal))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            foreach (string reference in referenced)
            {
                Assert.Contains(reference, allowedMoonLauncherRefs);
            }
        }

        [Theory]
        [InlineData("MoonLauncher.Abstractions", new string[0])]
        [InlineData("MoonLauncher.Core", new[] { "MoonLauncher.Abstractions" })]
        [InlineData("MoonLauncher.ViewModels", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core" })]
        [InlineData("MoonLauncher.Plugins", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core" })]
        [InlineData("MoonLauncher.PluginHost", new[] { "MoonLauncher.Abstractions" })]
        [InlineData("MoonLauncher.Wpf", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core", "MoonLauncher.ViewModels", "MoonLauncher.Plugins" })]
        [InlineData("MoonLauncher.Tui", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core", "MoonLauncher.ViewModels", "MoonLauncher.Plugins" })]
        [InlineData("MoonLauncher.Avalonia", new[] { "MoonLauncher.Abstractions", "MoonLauncher.Core", "MoonLauncher.ViewModels", "MoonLauncher.Plugins", "MoonLauncher.Tui" })]
        public void ProjectReferencesRespectOneWayDependencyGraph(string projectName, string[] allowedProjectRefs)
        {
            string csprojPath = Path.Combine(FindRepoRoot(), "src", projectName, projectName + ".csproj");
            Assert.True(File.Exists(csprojPath), "missing project file: " + csprojPath);

            XDocument doc = XDocument.Load(csprojPath);
            string[] projectRefs = doc.Descendants("ProjectReference")
                .Select(e => (string)e.Attribute("Include"))
                .Where(v => !string.IsNullOrEmpty(v))
                .Select(v => Path.GetFileNameWithoutExtension(v.Replace('\\', '/')))
                .ToArray();

            foreach (string reference in projectRefs)
            {
                Assert.Contains(reference, allowedProjectRefs);
            }
        }

        [Theory]
        [InlineData("MoonLauncher.Abstractions")]
        [InlineData("MoonLauncher.Core")]
        [InlineData("MoonLauncher.ViewModels")]
        [InlineData("MoonLauncher.Plugins")]
        public void SharedLayerProjectsHaveZeroPackageReferences(string projectName)
        {
            string csprojPath = Path.Combine(FindRepoRoot(), "src", projectName, projectName + ".csproj");
            XDocument doc = XDocument.Load(csprojPath);
            string[] packages = doc.Descendants("PackageReference")
                .Select(e => (string)e.Attribute("Include"))
                .Where(v => !string.IsNullOrEmpty(v))
                .ToArray();

            Assert.Empty(packages);
        }

        private static void CheckTypeNotForbidden(Type type)
        {
            if (type == null)
            {
                return;
            }

            string fullName = type.IsGenericType ? type.GetGenericTypeDefinition().FullName : type.FullName;
            if (!string.IsNullOrEmpty(fullName))
            {
                foreach (string forbiddenType in ForbiddenSharedTypeNames)
                {
                    Assert.NotEqual(forbiddenType, fullName);
                }

                foreach (string forbiddenNs in ForbiddenSharedNamespaces)
                {
                    Assert.False(
                        fullName.StartsWith(forbiddenNs + ".", StringComparison.Ordinal) || fullName == forbiddenNs,
                        "forbidden shared type: " + fullName);
                }
            }

            if (type.IsGenericType)
            {
                foreach (Type arg in type.GetGenericArguments())
                {
                    CheckTypeNotForbidden(arg);
                }
            }

            if (type.HasElementType)
            {
                CheckTypeNotForbidden(type.GetElementType());
            }
        }

        private static string FindRepoRoot()
        {
            string dir = Path.GetDirectoryName(typeof(SharedLayerReferenceTests).Assembly.Location);
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "MoonLauncher.sln")))
                {
                    return dir;
                }

                dir = Path.GetDirectoryName(dir);
            }

            throw new DirectoryNotFoundException("MoonLauncher.sln not found");
        }

        private static Assembly LoadAssembly(string assemblyName)
        {
            string directory = Path.GetDirectoryName(typeof(SharedLayerReferenceTests).Assembly.Location);
            return Assembly.LoadFrom(Path.Combine(directory, assemblyName + ".dll"));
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
            return LoadAssembly(assemblyName).GetReferencedAssemblies().Select(name => name.Name).ToArray();
        }
    }
}
