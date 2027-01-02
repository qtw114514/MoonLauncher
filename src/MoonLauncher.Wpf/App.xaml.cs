using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Ui.Maintenance;
using MoonLauncher.Core.Updates;
using MoonLauncher.ViewModels.Accounts;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Multiplayer;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Widgets;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Wpf.Services;
using Settings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Wpf
{
    public partial class App : Application
    {
        public App()
        {
            var bootSettings = new Settings();
            ThemeTokens.SetTheme(bootSettings.GetString("ui.theme", ThemeTokens.ThemeLightValue));
            string savedAccent = bootSettings.GetString("ui.accent", string.Empty);
            if (!string.IsNullOrEmpty(savedAccent))
            {
                ThemeTokens.TrySetAccent(savedAccent);
            }

            InitializeComponent();
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppPaths.EnsureDirectories();
            Log.UseFile(AppPaths.LogFile);

            var settings = new Settings();
            L.UseCulture(settings.GetString("ui.language", L.FallbackCulture));

            IUiDispatcher dispatcher = new UiDispatcher(System.Windows.Threading.Dispatcher.CurrentDispatcher);
            var http = new NetHttpClient(NetHttpClient.DefaultTimeout, settings);
            var downloader = new RacingDownloader(
                http.OpenStreamAsync,
                () => Math.Max(0, settings.GetInt("download.speedLimitKbps", 0)) * 1024);
            var fileDownloader = new Downloader(http, settings);
            var gameRepo = new GameRepo();
            var accountStore = new AccountStore(settings, new DpapiAccountCipher(), Path.Combine(AppPaths.ConfigDir, "accounts.json"));
            var accountService = new AccountService(accountStore);
            var microsoftAuth = new MicrosoftAuth(http);
            var yggdrasilAuth = new YggdrasilAuth(http);
            accountService.YggdrasilAuth = yggdrasilAuth;
            var javaManager = new JavaManager(http, fileDownloader, AppPaths.JavaDir, settings, null);
            var launchService = new LaunchService(AppPaths.GameDir, settings);
            launchService.AuthlibInjector = new AuthlibInjector(http, fileDownloader, AppPaths.GameDir, settings);
            var crashAnalyzer = new CrashAnalyzer();
            var gameInstaller = new GameInstaller(http, downloader, fileDownloader, AppPaths.GameDir, settings);
            var loaderInstaller = new LoaderInstaller(http, downloader, fileDownloader, AppPaths.GameDir, settings);
            var versionList = new VersionList(http, settings, downloader, Path.Combine(AppPaths.ConfigDir, "cache", "version_manifest_v2.json"));
            IAvatarService avatarService = new AvatarService(http, Path.Combine(AppPaths.ConfigDir, "avatars"));

            INavigationService navigation = new NavigationService();
            var dialogs = new DialogService();
            MoonLauncher.ViewModels.AsyncRelayCommand.UnhandledErrorHandler = ex => dialogs.ShowMessageAsync(
                L.Ui.ErrorTitle,
                string.Format(L.Ui.UnhandledErrorFormat, ex.GetType().FullName, ex.Message));
            var filePicker = new FilePickerService();
            IShellService shell = new ShellService();
            var clipboard = new ClipboardService();
            var notifications = new NotificationService(dispatcher);
            var imageDecoder = new ImageDecoder();
            var installService = new InstallService(http, downloader, fileDownloader, AppPaths.GameDir, settings, shell.TryMoveToRecycle);
            var taskService = new MoonLauncher.Core.Ui.Tasks.TaskService(settings);
            var maintenance = new MaintenanceService(http, crashAnalyzer, AppPaths.ConfigDir);

            Action requestShutdown = () => Current.Dispatcher.BeginInvoke(new Action(() => Current.Shutdown()));
            var updateFacade = new CoreUpdateFacade(
                http,
                settings,
                AppPaths.ConfigDir,
                CoreUpdateFacade.CurrentVersionText,
                CoreUpdateFacade.DetectIdentity("wpf"),
                requestShutdown);
            var javaFacade = new JavaFacadeAdapter(new JavaSettingsFacade(AppPaths.JavaDir, javaManager));

            var mainViewModel = new MainViewModel(dispatcher, navigation);
            var accounts = new AccountsViewModel(
                dispatcher,
                accountService,
                microsoftAuth,
                yggdrasilAuth,
                avatarService,
                imageDecoder,
                shell,
                clipboard,
                dialogs,
                filePicker,
                http);
            mainViewModel.AttachAccounts(accounts);
            accounts.ToastRequested = message => { var ignored = mainViewModel.ShowToastAsync(message); };
            mainViewModel.AttachTasks(new MoonLauncher.ViewModels.Ui.Tasks.TasksViewModel(dispatcher, taskService, dialogs));
            var widgetManager = new WidgetManager(Path.Combine(AppPaths.ConfigDir, "Widgets", "Installed"), settings);
            var widgetResources = new MoonLauncher.Core.Plugins.WidgetResourceService(
                fileDownloader,
                Path.Combine(AppPaths.ConfigDir, "Widgets", "Cache"));
            var widgetCommands = new MoonLauncher.Plugins.L0.L0CommandDispatcher();
            widgetCommands.Register("navigation.home", () => { navigation.NavigateTo(PageKeys.Home); return System.Threading.Tasks.Task.CompletedTask; });
            widgetCommands.Register("navigation.download", () => { navigation.NavigateTo(PageKeys.Download); return System.Threading.Tasks.Task.CompletedTask; });
            widgetCommands.Register("navigation.multiplayer", () => { navigation.NavigateTo(PageKeys.Multiplayer); return System.Threading.Tasks.Task.CompletedTask; });
            widgetCommands.Register("navigation.settings", () => { navigation.NavigateTo(PageKeys.Settings); return System.Threading.Tasks.Task.CompletedTask; });
            widgetCommands.Register("navigation.more", () => { navigation.NavigateTo(PageKeys.More); return System.Threading.Tasks.Task.CompletedTask; });
            widgetCommands.Register("theme.toggle", () =>
            {
                string next = ThemeTokens.CurrentTheme == ThemeTokens.ThemeDarkValue
                    ? ThemeTokens.ThemeLightValue
                    : ThemeTokens.ThemeDarkValue;
                ThemeTokens.SetTheme(next);
                settings.Set("ui.theme", next);
                return System.Threading.Tasks.Task.CompletedTask;
            });
            var widgetLayoutStore = new MoonLauncher.Core.Plugins.HomeWidgetLayoutStore(settings);
            HomeViewModel homeRef = null;
            var hostBridge = new MoonLauncher.ViewModels.Ui.Plugins.LauncherWidgetHostBridge(
                widgetCommands,
                () => MoonLauncher.ViewModels.Ui.Plugins.LauncherWidgetHostBridge.BuildLauncherStateJson(
                    "wpf",
                    ThemeTokens.CurrentTheme,
                    ThemeTokens.ColorAccent,
                    L.Culture,
                    navigation.CurrentPageKey,
                    homeRef == null || homeRef.SelectedVersion == null ? string.Empty : homeRef.SelectedVersion.Id,
                    homeRef == null || homeRef.Versions == null ? 0 : homeRef.Versions.Count,
                    homeRef == null || homeRef.SelectedAccount == null ? string.Empty : homeRef.SelectedAccount.UserName,
                    homeRef == null || homeRef.SelectedAccount == null ? string.Empty : homeRef.SelectedAccount.Kind.ToString(),
                    homeRef != null && homeRef.IsLaunching));
            widgetManager.HostBridge = hostBridge;
            var pluginUi = new MoonLauncher.ViewModels.Ui.Plugins.WidgetUiHostViewModel(
                widgetManager,
                widgetResources,
                shell,
                dispatcher,
                imageDecoder,
                widgetCommands,
                widgetLayoutStore,
                hostBridge);
            var home = new HomeViewModel(
                dispatcher,
                gameRepo,
                accountService,
                microsoftAuth,
                launchService,
                javaManager,
                crashAnalyzer,
                settings,
                dialogs,
                filePicker,
                shell,
                navigation,
                installService,
                avatarService,
                imageDecoder,
                taskService,
                widgetManager,
                pluginUi);
            homeRef = home;
            _ = pluginUi.ReloadAsync();
            home.ToastRequested = message => { var ignored = mainViewModel.ShowToastAsync(message); };
            home.OpenAccountManagerRequested = () => accounts.OpenManager();
            home.OpenNewAccountRequested = () => accounts.OpenAddDialog();
            installService.IsVersionRunning = home.IsVersionRunning;
            mainViewModel.AttachHome(home);
            mainViewModel.RegisterPage(PageKeys.Home, () => home);
            var versionSettings = new VersionSettingsViewModel(
                dispatcher,
                gameRepo,
                settings,
                home,
                installService,
                dialogs,
                filePicker,
                shell,
                navigation);
            versionSettings.ToastRequested = message => { var ignored = mainViewModel.ShowToastAsync(message); };
            home.OpenVersionSettingsRequested = version =>
            {
                versionSettings.OpenVersion(version);
                navigation.NavigateTo(PageKeys.VersionSettings);
            };
            mainViewModel.RegisterPage(PageKeys.VersionSettings, () => versionSettings);
            var versions = new VersionsViewModel(
                dispatcher,
                gameRepo,
                versionList,
                installService,
                shell,
                dialogs,
                taskService);
            var content = new ContentViewModel(
                dispatcher,
                new List<IContentProvider>
                {
                    new ModrinthProvider(http, () => settings.GetBool("mirrors.mcim", true)),
                    new CurseForgeProvider(http, () => CurseForgeProvider.BuiltInApiKey, () => settings.GetBool("mirrors.mcim", true)),
                },
                gameRepo,
                settings,
                new ContentDownloadService(gameRepo, http, fileDownloader, settings, installService),
                new ModpackImporter(gameRepo, fileDownloader, new CurseForgeProvider(http, () => CurseForgeProvider.BuiltInApiKey, () => settings.GetBool("mirrors.mcim", true)), settings),
                new ModpackExporter(gameRepo, new ModrinthProvider(http, () => settings.GetBool("mirrors.mcim", true)), settings),
                new McmodIntro(http),
                filePicker,
                dialogs,
                shell,
                taskService,
                new ContentIconService(http, settings),
                imageDecoder);
            home.IsInstallInProgress = () => versions.IsInstalling;
            versions.AttachContent(content);
            versions.ToastRequested = message => { var ignored = mainViewModel.ShowToastAsync(message); };
            content.ToastRequested = message => { var ignored = mainViewModel.ShowToastAsync(message); };
            content.OpenTaskDrawerRequested = () => mainViewModel.ShowTasksCommand.Execute(null);
            versions.OpenTaskDrawerRequested = () => mainViewModel.ShowTasksCommand.Execute(null);
            mainViewModel.AttachContent(content);
            versions.SelectSection("game");
            mainViewModel.AttachDownload(versions);
            mainViewModel.RegisterPage(PageKeys.Download, () => versions);
            mainViewModel.RegisterPage(PageKeys.Versions, () => versions);
            mainViewModel.RegisterPage(PageKeys.Content, () => content);
            var installGame = new InstallGameViewModel(versions, navigation);
            versions.OpenInstallPageRequested = installGame.Open;
            mainViewModel.RegisterPage(PageKeys.Install, () => installGame);
            var settingsViewModel = new SettingsViewModel(
                dispatcher,
                settings,
                shell,
                filePicker,
                updateFacade,
                javaFacade,
                navigation,
                accountService,
                avatarService,
                imageDecoder,
                taskService,
                dialogs);
            settingsViewModel.OpenTaskDrawerRequested = () => mainViewModel.ShowTasksCommand.Execute(null);
            mainViewModel.AttachSettings(settingsViewModel);
            mainViewModel.RegisterPage(PageKeys.Settings, () => settingsViewModel);
            mainViewModel.RegisterPage(PageKeys.More, () =>
            {
                var more = new MoreViewModel(
                    dispatcher,
                    maintenance,
                    updateFacade,
                    filePicker,
                    dialogs,
                    notifications,
                    shell,
                    clipboard,
                    navigation,
                    taskService);
                more.OpenTaskDrawerRequested = () => mainViewModel.ShowTasksCommand.Execute(null);
                mainViewModel.AttachMore(more);
                return more;
            });
            var widgetsViewModel = new WidgetsViewModel(dispatcher, widgetManager, filePicker, dialogs, notifications, navigation);
            mainViewModel.RegisterPage(PageKeys.Widgets, () => widgetsViewModel);
            var multiplayerBackends = new MultiplayerBackendSelector(
                account => null,
                account => null);
            var easyTierRuntime = new EasyTierProcessRuntime(settings, fileDownloader);
            var scaffoldingP2p = new ScaffoldingP2pService(easyTierRuntime);
            var multiplayer = new MultiplayerViewModel(
                dispatcher,
                accountService,
                multiplayerBackends,
                clipboard,
                dialogs,
                notifications,
                shell,
                filePicker,
                scaffoldingP2p,
                new ScaffoldingModListExporter(),
                () => home.SelectedVersion,
                version => ContentDirResolver.ResolveIsolation(gameRepo, settings, version == null ? null : version.Id),
                home.LaunchAsync,
                path => settings.Set(EasyTierProcessRuntime.PathSettingKey, path),
                gameRepo);
            multiplayer.SelectSection(MultiplayerSection.Taoware);
            mainViewModel.RegisterPage(PageKeys.Multiplayer, () => multiplayer);
            navigation.CurrentPageChanged += () =>
            {
                if (navigation.CurrentPageKey == PageKeys.Home)
                {
                    home.RefreshInstalledVersions();
                }
                else if (navigation.CurrentPageKey == PageKeys.Multiplayer)
                {
                    multiplayer.RefreshInstance();
                }
            };
            navigation.NavigateTo(PageKeys.Home);

            var window = new MainWindow();
            window.DataContext = mainViewModel;
            home.AfterLaunchRequested = action => window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (string.Equals(action, "close", StringComparison.Ordinal))
                {
                    window.Close();
                }
                else if (!string.Equals(action, "none", StringComparison.Ordinal))
                {
                    window.WindowState = WindowState.Minimized;
                }
            }));
            EventHandler contentRendered = null;
            contentRendered = (sender, args) =>
            {
                window.ContentRendered -= contentRendered;
                UpdateCleanup.ConfirmStartup();
                string rollbackReason = UpdateCleanup.ReadRollbackReason();
                if (!string.IsNullOrEmpty(rollbackReason))
                {
                    var ignored = dialogs.ShowMessageAsync(
                        L.Updates.RollbackTitle,
                        string.Format(L.Updates.RollbackMessageFormat, rollbackReason));
                }
            };
            window.ContentRendered += contentRendered;
            window.Show();
            accounts.NotifyRecoveryIfNeeded();

            Exit += (sender, args) =>
            {
                multiplayer.Dispose();
                versionSettings.Dispose();
                settings.SaveNow();
                try
                {
                    scaffoldingP2p.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Log.Warn("scaffolding shutdown failed: " + ex.Message);
                }
                finally
                {
                    scaffoldingP2p.Dispose();
                }
            };

            if (settings.GetBool("updates.autoCheck", true))
            {
                var updateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                updateTimer.Tick += async (sender, args) =>
                {
                    updateTimer.Stop();
                    try
                    {
                        UpdateCheckResult result = await updateFacade.CheckForUpdateAsync().ConfigureAwait(true);
                        if (result == null || !result.HasUpdate || result.Artifact == null)
                        {
                            return;
                        }

                        bool apply = await dialogs.ShowConfirmAsync(
                            UpdateDialogPrompt.BuildTitle(result),
                            UpdateDialogPrompt.BuildMessage(result)).ConfigureAwait(true);
                        if (result.IsForced)
                        {
                            if (apply)
                            {
                                await ApplyForcedUpdate(updateFacade, dialogs, mainViewModel, result, requestShutdown).ConfigureAwait(true);
                            }
                            else
                            {
                                requestShutdown();
                            }
                        }
                        else if (apply)
                        {
                            await settingsViewModel.ApplyUpdateConfirmedAsync(result).ConfigureAwait(true);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("auto update check failed: " + ex);
                    }
                };
                updateTimer.Start();
            }
        }

        private static async System.Threading.Tasks.Task ApplyForcedUpdate(
            CoreUpdateFacade updateFacade,
            DialogService dialogs,
            MainViewModel mainViewModel,
            UpdateCheckResult result,
            Action requestShutdown)
        {
            while (true)
            {
                try
                {
                    var progress = new Progress<double>(fraction =>
                    {
                        var ignored = mainViewModel.ShowToastAsync(
                            string.Format(L.More.UpdateDownloadingFormat, (int)Math.Round(fraction * 100)));
                    });
                    await updateFacade.DownloadAndApplyAsync(result, progress, CancellationToken.None).ConfigureAwait(true);
                    return;
                }
                catch (Exception ex)
                {
                    Log.Error("forced update failed: " + ex);
                    bool retry = await dialogs.ShowRetryAsync(
                        L.More.ForcedUpdateTitle,
                        string.Format(L.More.UpdateFailedFormat, UpdateErrorMessage.Describe(ex)),
                        L.More.UpdateRetry).ConfigureAwait(true);
                    if (!retry)
                    {
                        requestShutdown();
                        return;
                    }
                }
            }
        }
    }
}
