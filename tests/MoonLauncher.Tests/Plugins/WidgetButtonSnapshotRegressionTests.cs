using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.ViewModels.Ui.Plugins;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WidgetButtonSnapshotRegressionTests
    {
        [Fact]
        public void SnapshotCopyPreservesInvokeActionMethodArgsAndExtract()
        {
            string json = "{\"schema\":1,\"id\":\"p\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"slot\":\"home.right\",\"layout\":{\"type\":\"button\",\"label\":\"b\",\"style\":\"primary\",\"action\":{\"type\":\"invokeWidget\",\"method\":\"counter.get\",\"args\":\"{\\\"n\\\":1}\",\"extract\":{\"result\":\"data.value\"}}}}]}";
            L0PluginManifest manifest = L0ManifestParser.ParseDeclarative(json);
            var primitive = (L0WidgetPrimitive)manifest.Primitives[0];

            WidgetContributionDefinition copy = WidgetContributionSnapshot.Copy(primitive.Contribution, value => value);
            WidgetActionDefinition action = copy.Layout.Action;

            Assert.Equal("invokeWidget", action.Type);
            Assert.Equal("counter.get", action.Method);
            Assert.Contains("\"n\":1", action.Args.Replace(" ", string.Empty));
            Assert.Equal("data.value", action.Extract["result"]);
            Assert.NotSame(primitive.Contribution.Layout.Action.Extract, action.Extract);
            Assert.Equal("primary", copy.Layout.Style);
        }

        [Fact]
        public void CanRunOnlyForEnabledExecutableL1Rows()
        {
            var declarativeWidget = new InstalledWidget("p-text", "w", "1", "T", string.Empty, string.Empty, true, "l1", null, null);
            var compiledWidget = new InstalledWidget("p-bin", "w", "1", "T", string.Empty, string.Empty, true, "l1", null, null);
            var l0Widget = new InstalledWidget("p-l0", "w", "1", "T", string.Empty, string.Empty, true, "l0", null, null);

            Assert.False(new WidgetRowViewModel(declarativeWidget, false).CanRun);
            Assert.True(new WidgetRowViewModel(compiledWidget, true).CanRun);
            Assert.False(new WidgetRowViewModel(l0Widget, true).CanRun);

            var disabled = new InstalledWidget("p-bin", "w", "1", "T", string.Empty, string.Empty, false, "l1", null, null);
            Assert.False(new WidgetRowViewModel(disabled, true).CanRun);
        }

        [Fact]
        public async Task InvokeWidgetOnAppPageSlotRefreshesPageRoot()
        {
            var manager = new FakePackageManager { ResultJson = "{\"value\":\"42\"}" };
            manager.Items.Add(new InstalledWidget("p", "w", "1", "T", string.Empty, string.Empty, true, "l1", null,
                new WidgetContributionDefinition
                {
                    Slot = "app.page",
                    PageKey = "custom-page",
                    Defaults = new Dictionary<string, string> { { "value", "0" } },
                    Layout = new WidgetLayoutNodeDefinition
                    {
                        Type = "stack",
                        Children = new List<WidgetLayoutNodeDefinition>
                        {
                            new WidgetLayoutNodeDefinition { Type = "text", Content = "%value" },
                            new WidgetLayoutNodeDefinition
                            {
                                Type = "button",
                                Label = "Run",
                                Style = "primary",
                                Action = new WidgetActionDefinition { Type = "invokeWidget", Method = "get" }
                            }
                        }
                    }
                }));

            var host = new WidgetUiHostViewModel(manager, new FakeResourceService(), null, new ImmediateUiDispatcher());
            await host.ReloadAsync();

            WidgetPageViewModel page = Assert.Single(host.Pages);
            WidgetNodeViewModel originalRoot = page.Root;
            var stack = Assert.IsType<WidgetStackNodeViewModel>(page.Root);
            var button = Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[1]);
            Assert.Equal("primary", button.Style);

            button.ClickCommand.Execute(null);
            await WaitUntilAsync(() =>
            {
                var current = page.Root as WidgetStackNodeViewModel;
                return current != null && !ReferenceEquals(current, originalRoot)
                    && ((WidgetTextNodeViewModel)current.Children[0]).Text == "42";
            });

            Assert.Null(host.LastActionError);
        }

        [Fact]
        public async Task InvokeWidgetFailureRaisesActionFailedEvent()
        {
            var manager = new FakePackageManager { Error = new InvalidOperationException("boom") };
            manager.Items.Add(new InstalledWidget("p", "w", "1", "T", string.Empty, string.Empty, true, "l1", null,
                new WidgetContributionDefinition
                {
                    Slot = "settings.section",
                    Layout = new WidgetLayoutNodeDefinition
                    {
                        Type = "button",
                        Label = "Run",
                        Action = new WidgetActionDefinition { Type = "invokeWidget", Method = "get" }
                    }
                }));

            var host = new WidgetUiHostViewModel(manager, new FakeResourceService(), null, new ImmediateUiDispatcher());
            string reported = null;
            host.ActionFailed += message => reported = message;
            await host.ReloadAsync();

            var section = Assert.Single(host.SettingsSections);
            var button = Assert.IsType<WidgetButtonNodeViewModel>(section.Root);
            button.ClickCommand.Execute(null);

            await WaitUntilAsync(() => host.LastActionError == L.Widgets.ErrorPluginExec);
            Assert.Equal(L.Widgets.ErrorPluginExec, reported);
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            for (int i = 0; i < 100; i++)
            {
                if (condition())
                {
                    return;
                }

                await Task.Delay(20).ConfigureAwait(false);
            }

            Assert.True(condition(), "condition was not met before timeout");
        }

        private sealed class ImmediateUiDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class FakeResourceService : IWidgetResourceService
        {
            public Task<IDictionary<string, string>> FetchFieldsAsync(string url, IDictionary<string, string> extract, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
            {
                return Task.FromResult<IDictionary<string, string>>(new Dictionary<string, string>());
            }

            public Task<byte[]> FetchImageAsync(string url, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
            {
                return Task.FromResult<byte[]>(null);
            }
        }

        private sealed class FakePackageManager : IWidgetManager, IWidgetPackageManager
        {
            public readonly List<InstalledWidget> Items = new List<InstalledWidget>();
            public string ResultJson = "{}";
            public Exception Error;

            public event EventHandler Changed { add { } remove { } }

            public Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult<IList<InstalledWidget>>(new List<InstalledWidget>(Items));
            }

            public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken)
            {
                return Task.FromResult(new WidgetInstallResult("p", "1", Items));
            }

            public Task<WidgetInstallResult> InstallAsync(string sourcePath, IEnumerable<string> grantedDomains, CancellationToken cancellationToken)
            {
                return InstallAsync(sourcePath, cancellationToken);
            }

            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken)
            {
                return Task.FromResult(Items[0]);
            }

            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken)
            {
                return Task.FromResult(0);
            }

            public Task<string> InvokeL1Async(string pluginId, string widgetId, string method, string argumentsJson, CancellationToken cancellationToken)
            {
                if (Error != null)
                {
                    return Task.FromException<string>(Error);
                }

                return Task.FromResult(ResultJson);
            }
        }
    }
}
