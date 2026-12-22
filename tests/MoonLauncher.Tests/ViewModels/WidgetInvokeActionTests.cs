using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetInvokeActionTests
    {
        [Fact]
        public void ParserAcceptsInvokeWidgetActionAndDefaultsArgs()
        {
            string json = WrapAction("{\"type\":\"invokeWidget\",\"method\":\"counter.get_v1-x\",\"args\":{\"n\":1},\"extract\":{\"result\":\"data.value\",\"first\":\"items[0].name\"}}");
            var manifest = L0ManifestParser.ParseDeclarative(json);
            var widget = (L0WidgetPrimitive)manifest.Primitives[0];
            WidgetLayoutNodeDefinition button = widget.Contribution.Layout;
            WidgetActionDefinition action = button.Action;
            Assert.Equal("invokeWidget", action.Type);
            Assert.Equal("counter.get_v1-x", action.Method);
            Assert.Contains("\"n\":1", action.Args.Replace(" ", string.Empty));
            Assert.Equal("data.value", action.Extract["result"]);
            Assert.Equal("items[0].name", action.Extract["first"]);

            string minimal = WrapAction("{\"type\":\"invokeWidget\",\"method\":\"get\"}");
            var minimalWidget = (L0WidgetPrimitive)L0ManifestParser.ParseDeclarative(minimal).Primitives[0];
            Assert.Equal("{}", minimalWidget.Contribution.Layout.Action.Args);
            Assert.Null(minimalWidget.Contribution.Layout.Action.Extract);
        }

        [Fact]
        public void ParserRejectsInvalidInvokeWidgetAndMixedActions()
        {
            string[] badActions =
            {
                "{\"type\":\"invokeWidget\"}",
                "{\"type\":\"invokeWidget\",\"method\":\"\"}",
                "{\"type\":\"invokeWidget\",\"method\":\"bad method\"}",
                "{\"type\":\"invokeWidget\",\"method\":\"get;rm\"}",
                "{\"type\":\"invokeWidget\",\"method\":\"" + new string('a', 65) + "\"}",
                "{\"type\":\"invokeWidget\",\"method\":\"get\",\"url\":\"https://example.com\"}",
                "{\"type\":\"openUrl\",\"url\":\"https://example.com\",\"method\":\"get\"}",
                "{\"type\":\"invokeWidget\",\"method\":\"get\",\"unknown\":1}",
                "{\"type\":\"invokeWidget\",\"method\":\"get\",\"args\":\"{not json\"}",
                "{\"type\":\"other\",\"method\":\"get\"}"
            };

            foreach (string action in badActions)
            {
                Assert.Throws<PluginManifestException>(() => L0ManifestParser.ParseDeclarative(WrapAction(action)));
            }
        }

        [Fact]
        public async Task InvokeWidgetButtonCallsPluginExtractsFieldsAndRebuildsCardRoot()
        {
            var manager = new FakeManager();
            manager.ResultJson = "{\"data\":{\"value\":\"42\"},\"missing\":true}";
            manager.Items.Add(CreateWidget(true, new WidgetLayoutNodeDefinition
            {
                Type = "stack",
                Children = new List<WidgetLayoutNodeDefinition>
                {
                    new WidgetLayoutNodeDefinition { Type = "text", Content = "值:%result", Role = "title" },
                    new WidgetLayoutNodeDefinition
                    {
                        Type = "button",
                        Label = "Run",
                        Action = new WidgetActionDefinition
                        {
                            Type = "invokeWidget",
                            Method = "get",
                            Args = "{\"x\":1}",
                            Extract = new Dictionary<string, string> { { "result", "data.value" } }
                        }
                    },
                    new WidgetLayoutNodeDefinition { Type = "button", Label = "NoAction" }
                }
            }));

            var host = new WidgetUiHostViewModel(manager, new FakeResources(), null, new InlineDispatcher());
            await host.ReloadAsync();
            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            WidgetNodeViewModel originalRoot = card.Root;
            var stack = Assert.IsType<WidgetStackNodeViewModel>(card.Root);
            Assert.Equal(2, stack.Children.Count);
            var button = Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[1]);

            button.ClickCommand.Execute(null);
            await WaitUntilAsync(() =>
            {
                var currentStack = card.Root as WidgetStackNodeViewModel;
                return currentStack != null
                    && !ReferenceEquals(currentStack, originalRoot)
                    && TextOf(currentStack) == "值:42";
            });

            Assert.Single(manager.Calls);
            Assert.Equal(Tuple.Create("p", "w", "get", "{\"x\":1}"), manager.Calls[0]);
            Assert.Null(host.LastActionError);
        }

        [Fact]
        public async Task InvokeWidgetWithoutExtractMergesTopLevelScalars()
        {
            var manager = new FakeManager { ResultJson = "{\"result\":\"top-value\",\"nested\":{\"skip\":1}}" };
            manager.Items.Add(CreateWidget(true, new WidgetLayoutNodeDefinition
            {
                Type = "stack",
                Children = new List<WidgetLayoutNodeDefinition>
                {
                    new WidgetLayoutNodeDefinition { Type = "text", Content = "%result" },
                    new WidgetLayoutNodeDefinition
                    {
                        Type = "button",
                        Action = new WidgetActionDefinition { Type = "invokeWidget", Method = "ping" }
                    }
                }
            }));

            var host = new WidgetUiHostViewModel(manager, new FakeResources(), null, new InlineDispatcher());
            await host.ReloadAsync();
            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            var stack = Assert.IsType<WidgetStackNodeViewModel>(card.Root);
            Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[1]).ClickCommand.Execute(null);

            await WaitUntilAsync(() => card.Root is WidgetStackNodeViewModel s && TextOf(s) == "top-value");
        }

        [Fact]
        public async Task DisabledCardSkipsRpcAndReportsDisabledError()
        {
            var manager = new FakeManager { ResultJson = "{}" };
            manager.Items.Add(CreateWidget(true, new WidgetLayoutNodeDefinition
            {
                Type = "button",
                Action = new WidgetActionDefinition { Type = "invokeWidget", Method = "get" }
            }));
            var host = new WidgetUiHostViewModel(manager, new FakeResources(), null, new InlineDispatcher());
            await host.ReloadAsync();
            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            var button = Assert.IsType<WidgetButtonNodeViewModel>(card.Root);
            manager.Items.Clear();
            manager.Items.Add(CreateWidget(false, card));

            button.ClickCommand.Execute(null);
            await WaitUntilAsync(() => host.LastActionError == L.Widgets.ErrorPluginDisabled);

            Assert.Empty(manager.Calls);
        }

        [Fact]
        public async Task RemoteFailureIsCaughtAndReportedAsPluginExecError()
        {
            var manager = new FakeManager { Error = new PluginRemoteException(500, "boom secret path") };
            manager.Items.Add(CreateWidget(true, new WidgetLayoutNodeDefinition
            {
                Type = "button",
                Action = new WidgetActionDefinition { Type = "invokeWidget", Method = "get" }
            }));
            var host = new WidgetUiHostViewModel(manager, new FakeResources(), null, new InlineDispatcher());
            await host.ReloadAsync();
            var button = Assert.IsType<WidgetButtonNodeViewModel>(Assert.Single(host.HomeCards).Root);

            button.ClickCommand.Execute(null);
            await WaitUntilAsync(() => host.LastActionError == L.Widgets.ErrorPluginExec);

            Assert.Single(manager.Calls);
        }

        private static string WrapAction(string action)
        {
            return "{\"schema\":1,\"id\":\"p\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"slot\":\"home.right\",\"layout\":{\"type\":\"button\",\"label\":\"b\",\"action\":"
                + action + "}}]}";
        }

        private static InstalledWidget CreateWidget(bool enabled, WidgetLayoutNodeDefinition layout)
        {
            return new InstalledWidget("p", "w", "1", "Title", string.Empty, string.Empty, enabled, "l1", null,
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    Defaults = new Dictionary<string, string> { { "result", "默认" } },
                    Layout = layout
                });
        }

        private static InstalledWidget CreateWidget(bool enabled, WidgetCardViewModel card)
        {
            return CreateWidget(enabled, new WidgetLayoutNodeDefinition { Type = "text", Content = "x" });
        }

        private static string TextOf(WidgetNodeViewModel node)
        {
            var text = node as WidgetTextNodeViewModel;
            if (text != null)
            {
                return text.Text;
            }

            var stack = node as WidgetStackNodeViewModel;
            return stack != null ? string.Concat(stack.Children.Select(TextOf)) : string.Empty;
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

        private sealed class PluginRemoteException : Exception
        {
            public PluginRemoteException(int code, string message) : base(message) { Code = code; }
            public int Code { get; }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class FakeResources : IWidgetResourceService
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

        private sealed class FakeManager : IWidgetManager, IWidgetPackageManager
        {
            public readonly List<InstalledWidget> Items = new List<InstalledWidget>();
            public readonly List<Tuple<string, string, string, string>> Calls = new List<Tuple<string, string, string, string>>();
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
                Calls.Add(Tuple.Create(pluginId, widgetId, method, argumentsJson));
                if (Error != null)
                {
                    return Task.FromException<string>(Error);
                }

                return Task.FromResult(ResultJson);
            }
        }
    }
}
