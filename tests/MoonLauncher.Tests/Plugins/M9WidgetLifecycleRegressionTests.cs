using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using LauncherSettings = MoonLauncher.Core.Settings.Settings;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Packaging;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class M9WidgetLifecycleRegressionTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-m9-lifecycle-" + Guid.NewGuid().ToString("N"));

        public M9WidgetLifecycleRegressionTests()
        {
            Directory.CreateDirectory(_directory);
        }

        [Fact]
        public async Task UninstallStopsL1SessionsBeforeDeletingPackageDirectory()
        {
            using var settings = new LauncherSettings(Path.Combine(_directory, "order-settings.json"));
            var manager = new WidgetManager(Path.Combine(_directory, "installed-order"), settings);
            await InstallCounterAsync(manager);

            string packageDirectory = Path.Combine(manager.Packages.PackagesDirectory, "sample-l1-counter");
            Assert.True(Directory.Exists(packageDirectory));

            int stopCalls = 0;
            bool packageExistedDuringStop = false;
            manager.L1SessionsStopHookForTests = pluginId =>
            {
                stopCalls++;
                packageExistedDuringStop = Directory.Exists(packageDirectory);
                return Task.CompletedTask;
            };

            await manager.UninstallAsync("sample-l1-counter", CancellationToken.None);

            Assert.Equal(1, stopCalls);
            Assert.True(packageExistedDuringStop);
            Assert.False(Directory.Exists(packageDirectory));
            Assert.Null(settings.GetNode("plugins.sample-l1-counter.activeVersion"));
            manager.Dispose();
        }

        [Fact]
        public async Task UninstallContinuesPackageCleanupWhenSessionStopHookThrows()
        {
            using var settings = new LauncherSettings(Path.Combine(_directory, "fault-settings.json"));
            var manager = new WidgetManager(Path.Combine(_directory, "installed-fault"), settings);
            await InstallCounterAsync(manager);

            settings.Set("plugins.sample-l1-counter.0.9.0.grantedDomains", "example.com");
            settings.SaveNow();
            string packageDirectory = Path.Combine(manager.Packages.PackagesDirectory, "sample-l1-counter");
            manager.L1SessionsStopHookForTests = _ => throw new InvalidOperationException("simulated stop failure");

            await manager.UninstallAsync("sample-l1-counter", CancellationToken.None);

            Assert.False(Directory.Exists(packageDirectory));
            Assert.Null(settings.GetNode("plugins.sample-l1-counter.activeVersion"));
            Assert.Null(settings.GetNode("plugins.sample-l1-counter.0.9.0.grantedDomains"));
            manager.Dispose();
        }

        [Fact]
        public async Task ConcurrentInvokeDisableAndUninstallNeverThrowNullReference()
        {
            using var settings = new LauncherSettings(Path.Combine(_directory, "race-settings.json"));
            var manager = new WidgetManager(Path.Combine(_directory, "installed-race"), settings);
            await InstallCounterAsync(manager);
            string fakeHost = Path.Combine(_directory, "fake-host.dll");
            File.WriteAllText(fakeHost, "not a real host");
            settings.Set("plugins.l1HostPath", fakeHost);
            settings.SaveNow();
            await manager.SetEnabledAsync("sample-l1-counter", "sample-widget", true, CancellationToken.None);

            var failures = new List<Exception>();
            var invokes = new List<Task>();
            for (int i = 0; i < 8; i++)
            {
                invokes.Add(Task.Run(async () =>
                {
                    try
                    {
                        await manager.InvokeL1Async("sample-l1-counter", "sample-widget", "increment", "null", CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        lock (failures)
                        {
                            failures.Add(ex);
                        }
                    }
                }));
            }

            await manager.SetEnabledAsync("sample-l1-counter", "sample-widget", false, CancellationToken.None);
            await Task.WhenAll(invokes);
            Assert.DoesNotContain(failures, ex => ex is NullReferenceException);

            InvalidOperationException disabled = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                manager.InvokeL1Async("sample-l1-counter", "sample-widget", "increment", "null", CancellationToken.None));
            Assert.Equal(L.Widgets.ErrorPluginDisabled, disabled.Message);
            await manager.UninstallAsync("sample-l1-counter", CancellationToken.None);
            manager.Dispose();
        }

        private async Task InstallCounterAsync(WidgetManager manager)
        {
            string packageDir = Path.Combine(FindRoot(), "plugins", "l1-widget-template", "package");
            string mlp = Path.Combine(_directory, "counter-" + Guid.NewGuid().ToString("N") + ".mlp");
            using RSA rsa = RSA.Create(2048);
            manager.Packages.AddTrustedKey("m9-test", rsa);
            MlpPackageBuilder.Pack(packageDir, mlp, rsa, "m9-test");
            await manager.InstallAsync(mlp, CancellationToken.None);
        }

        private static string FindRoot()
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

            throw new InvalidOperationException("repository root not found");
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, true);
                }
            }
            catch
            {
            }
        }
    }
}
