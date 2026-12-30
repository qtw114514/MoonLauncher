using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Packaging;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WidgetTrustAndLocaleRegressionTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public WidgetTrustAndLocaleRegressionTests()
        {
            Directory.CreateDirectory(_directory);
        }

        [Fact]
        public async Task PluginLocaleFollowsLauncherCultureAndRaisesChangedOnSwitch()
        {
            string previousCulture = L.Culture;
            System.Globalization.CultureInfo previousUiCulture = System.Globalization.CultureInfo.CurrentUICulture;
            string path = Path.Combine(_directory, "localized.mlp");
            File.WriteAllText(path, "{\"schema\":1,\"id\":\"localized-card\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"locale\",\"culture\":\"zh-CN\",\"entries\":{\"widget.title\":\"中文标题\"}},{\"type\":\"locale\",\"culture\":\"en-US\",\"entries\":{\"widget.title\":\"English title\"}},{\"type\":\"widget\",\"id\":\"card\",\"title\":\"@widget.title\",\"slot\":\"home.right\"}]}");
            try
            {
                L.UseCulture("zh-CN");
                using (var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "locale-settings.json")))
                using (var manager = new WidgetManager(Path.Combine(_directory, "locale-installed"), settings))
                {
                    await manager.InstallAsync(path, CancellationToken.None);
                    Assert.Equal("中文标题", (await manager.GetWidgetsAsync(CancellationToken.None)).Single().Title);
                    int changes = 0;
                    manager.Changed += (sender, args) => changes++;
                    L.UseCulture("en-US");
                    Assert.Equal("English title", (await manager.GetWidgetsAsync(CancellationToken.None)).Single().Title);
                    Assert.True(changes >= 1);
                    L.UseCulture("zh-CN");
                    Assert.Equal("中文标题", (await manager.GetWidgetsAsync(CancellationToken.None)).Single().Title);
                }
            }
            finally
            {
                L.UseCulture(previousCulture);
                System.Globalization.CultureInfo.CurrentUICulture = previousUiCulture;
            }
        }

        [Fact]
        public async Task UnsignedL1RequiresExplicitConfirmationAndTrustedKeyPersists()
        {
            string packageDirectory = Path.Combine(_directory, "l1-src");
            Directory.CreateDirectory(packageDirectory);
            byte[] payload = Encoding.UTF8.GetBytes("test-plugin-assembly");
            File.WriteAllBytes(Path.Combine(packageDirectory, "plugin.dll"), payload);
            string manifest = "{\"schema\":1,\"id\":\"unsigned-l1\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"plugin.dll\",\"sha256\":\"" + new string('0', 64) + "\",\"widgets\":[{\"type\":\"widget\",\"id\":\"card\",\"title\":\"Card\"}]}";
            File.WriteAllText(Path.Combine(packageDirectory, "manifest.json"), manifest);
            string unsignedMlp = Path.Combine(_directory, "unsigned-l1.mlp");
            MlpPackageBuilder.Pack(packageDirectory, unsignedMlp);
            string root = Path.Combine(_directory, "store");
            using (var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "store-settings.json")))
            {
                var store = new WidgetPackageStore(root, settings);
                WidgetPackageException rejected = Assert.Throws<WidgetPackageException>(() => store.Install(unsignedMlp, null));
                Assert.Equal("signature", rejected.Code);
                Assert.False(Directory.Exists(Path.Combine(root, "Packages", "unsigned-l1")));
            }

            using (var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "manager-settings.json")))
            using (var manager = new WidgetManager(Path.Combine(_directory, "managed"), settings))
            {
                await Assert.ThrowsAsync<WidgetPackageException>(() => manager.InstallAsync(unsignedMlp, CancellationToken.None));
                WidgetInstallResult allowed = await manager.InstallAsync(unsignedMlp, null, true, CancellationToken.None);
                Assert.Equal("unsigned-l1", allowed.PluginId);
            }

            string signedId = "signed-l1";
            string signedSource = Path.Combine(_directory, "signed-src");
            Directory.CreateDirectory(signedSource);
            File.WriteAllBytes(Path.Combine(signedSource, "plugin.dll"), payload);
            File.WriteAllText(Path.Combine(signedSource, "manifest.json"), manifest.Replace("unsigned-l1", signedId));
            string signedMlp = Path.Combine(_directory, "signed-l1.mlp");
            using (RSA rsa = RSA.Create(2048))
            {
                MlpPackageBuilder.Pack(signedSource, signedMlp, rsa, "release.key");
                using (var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "signed-settings.json")))
                {
                    var store = new WidgetPackageStore(root, settings);
                    Assert.Equal("signature", Assert.Throws<WidgetPackageException>(() => store.Install(signedMlp, null)).Code);
                    string publicKeyPath = Path.Combine(_directory, "public.xml");
                    File.WriteAllText(publicKeyPath, rsa.ToXmlString(false));
                    string generatedKeyId = store.AddTrustedKeySource("release.key", publicKeyPath);
                    Assert.False(string.IsNullOrEmpty(generatedKeyId));
                }

                using (var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "signed-settings.json")))
                {
                    var reloaded = new WidgetPackageStore(root, settings);
                    MlpPackage installed = reloaded.Install(signedMlp, null);
                    Assert.Equal(signedId, installed.Id);
                    Assert.True(installed.SignatureVerified);
                }
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }
    }
}
