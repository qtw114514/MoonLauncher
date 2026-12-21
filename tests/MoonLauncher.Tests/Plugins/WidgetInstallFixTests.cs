using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Plugins.Packaging;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WidgetInstallFixTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-widget-install-fix-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Fact]
        public void InstallReportsAllMissingNetworkDomainsInSingleException()
        {
            string[] domains = { "a.example.com", "b.example.com", "c.example.com", "d.example.com", "e.example.com", "f.example.com" };
            string source = Path.Combine(_directory, "src");
            Directory.CreateDirectory(source);
            string permissions = string.Join(",", domains.Select(d => "{\"type\":\"network\",\"domain\":\"" + d + "\"}").ToArray());
            File.WriteAllText(Path.Combine(source, "manifest.json"),
                "{\"schema\":1,\"id\":\"multi-net\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"permissions\":[" + permissions + "],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\"}]}");
            string mlp = Path.Combine(_directory, "multi-net.mlp");
            MlpPackageBuilder.Pack(source, mlp);

            using (var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "settings.json")))
            {
                var store = new WidgetPackageStore(Path.Combine(_directory, "store"), settings);

                WidgetPackageException ex = Assert.Throws<WidgetPackageException>(() => store.Install(mlp, null));
                Assert.Equal("permission", ex.Code);
                Assert.NotNull(ex.MissingPermissions);
                Assert.Equal(domains, ex.MissingPermissions.ToArray());

                WidgetPackageException partial = Assert.Throws<WidgetPackageException>(() => store.Install(mlp, new[] { "a.example.com", "c.example.com" }));
                Assert.Equal(new[] { "b.example.com", "d.example.com", "e.example.com", "f.example.com" }, partial.MissingPermissions.ToArray());

                store.Install(mlp, domains);
                Assert.Equal(domains, store.GrantedDomains("multi-net", "1.0.0").ToArray());
            }
        }
    }
}
