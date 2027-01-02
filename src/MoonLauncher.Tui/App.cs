using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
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
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.Core.Updates;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Tui.Services;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Accounts;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Multiplayer;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Tasks;
using MoonLauncher.ViewModels.Ui.Widgets;
using Terminal.Gui;
using Settings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tui
{
    public static class TuiApp
    {
        private static DialogService _dialogs;

        public static int Run(string updateUiIdentity = "tui")
        {
            ConsoleAttachment.EnsureAttached();
            AppPaths.EnsureDirectories();
            Log.UseFile(AppPaths.LogFile);

            var settings = new Settings();
            L.UseCulture(settings.GetString("ui.language", L.FallbackCulture));
            if (PlatformInfo.IsWindows)
            {
                if (!ConsoleModes.TryEnableVt(out bool consoleRedirected))
                {
                    Console.Error.WriteLine(consoleRedirected ? L.Ui.TuiConsoleRedirected : L.Ui.TuiConsoleUnsupported);
                    return 1;
                }

                Application.ForceDriver = "NetDriver";
            }

            ThemeTokens.SetTheme(settings.GetString("ui.theme", ThemeTokens.ThemeDarkValue));
            string savedAccent = settings.GetString("ui.accent", string.Empty);
            if (!string.IsNullOrEmpty(savedAccent))
            {
                ThemeTokens.TrySetAccent(savedAccent);
            }

            TuiTheme.ConfigureDriverColorMode();
            Application.Init();

            try
            {
                TuiTheme.SyncAfterDriverInit();
                IUiDispatcher dispatcher = new UiDispatcher();
                var http = new NetHttpClient(NetHttpClient.DefaultTimeout, settings);
                var downloader = new RacingDownloader(
                    http.OpenStreamAsync,
                    () => Math.Max(0, settings.GetInt("download.speedLimitKbps", 0)) * 1024);
                var fileDownloader = new Downloader(http, settings);
                var gameRepo = new GameRepo();
                var accountCipher = new PlatformAccountCipher(AppPaths.ConfigDir);
                var accountStore = new AccountStore(settings, accountCipher, Path.Combine(AppPaths.ConfigDir, "accounts.json"));
                var accountService = new AccountService(accountStore);
                var microsoftAuth = new MicrosoftAuth(http);
                var yggdrasilAuth = new YggdrasilAuth(http);
                accountService.YggdrasilAuth = yggdrasilAuth;
                var javaManager = new JavaManager(http, fileDownloader, AppPaths.JavaDir, settings, null);
                var launchService = new LaunchService(AppPaths.GameDir, settings);
                launchService.AuthlibInjector = new AuthlibInjector(http, fileDownloader, AppPaths.GameDir, settings);
                var crashAnalyzer = new CrashAnalyzer();
                var versionList = new VersionList(http, settings, downloader, Path.Combine(AppPaths.ConfigDir, "cache", "version_manifest_v2.json"));
                var avatarService = new AvatarService(http, Path.Combine(AppPaths.ConfigDir, "avatars"));

                INavigationService navigation = new NavigationService();
                var dialogs = new DialogService(dispatcher);
                _dialogs = dialogs;
                var filePicker = new FilePickerService(dispatcher);
                var shell = new ShellService();
                var clipboard = new ClipboardService();
                var notifications = new NotificationService(dispatcher);
                var imageDecoder = new ImageDecoder();
                var installService = new InstallService(http, downloader, fileDownloader, AppPaths.GameDir, settings, shell.TryMoveToRecycle);

                Action requestShutdown = () => dispatcher.Post(() => Application.RequestStop());
                var updateFacade = new CoreUpdateFacade(
                    http,
                    settings,
                    AppPaths.ConfigDir,
                    CoreUpdateFacade.CurrentVersionText,
                    CoreUpdateFacade.DetectIdentity(string.IsNullOrEmpty(updateUiIdentity) ? "tui" : updateUiIdentity),
                    requestShutdown);
                var javaFacade = new JavaFacadeAdapter(new JavaSettingsFacade(AppPaths.JavaDir, javaManager));
                var maintenance = new MaintenanceService(http, crashAnalyzer, AppPaths.ConfigDir);
                var taskService = new TaskService(settings);

                var mainViewModel = new MainViewModel(dispatcher, navigation);
                notifications.Attach(mainViewModel);

                var accounts = new AccountsViewModel(
                    dispatcher,
                    accountService,
                    microsoftAuth,
                    yggdrasilAuth,
                    avatarService,
                    imageDecoder,
                    shell,
                    clipboard,
                    dialogs);
                mainViewModel.AttachAccounts(accounts);
                accounts.ToastRequested = message => { var ignored = mainViewModel.ShowToastAsync(message); };
                var tasks = new TasksViewModel(dispatcher, taskService);
                mainViewModel.AttachTasks(tasks);

                var widgetManager = new WidgetManager(Path.Combine(AppPaths.ConfigDir, "Widgets", "Installed"), settings);
                var widgetResources = new MoonLauncher.Core.Plugins.WidgetResourceService(
                    fileDownloader,
                    Path.Combine(AppPaths.ConfigDir, "Widgets", "Cache"));
                var widgetCommands = new L0CommandDispatcher();
                widgetCommands.Register("navigation.home", () => { navigation.NavigateTo(PageKeys.Home); return Task.CompletedTask; });
                widgetCommands.Register("navigation.download", () => { navigation.NavigateTo(PageKeys.Download); return Task.CompletedTask; });
                widgetCommands.Register("navigation.multiplayer", () => { navigation.NavigateTo(PageKeys.Multiplayer); return Task.CompletedTask; });
                widgetCommands.Register("navigation.settings", () => { navigation.NavigateTo(PageKeys.Settings); return Task.CompletedTask; });
                widgetCommands.Register("navigation.more", () => { navigation.NavigateTo(PageKeys.More); return Task.CompletedTask; });
                widgetCommands.Register("theme.toggle", () =>
                {
                    string next = ThemeTokens.CurrentTheme == ThemeTokens.ThemeDarkValue
                        ? ThemeTokens.ThemeLightValue
                        : ThemeTokens.ThemeDarkValue;
                    ThemeTokens.SetTheme(next);
                    settings.Set("ui.theme", next);
                    return Task.CompletedTask;
                });
                var widgetLayoutStore = new MoonLauncher.Core.Plugins.HomeWidgetLayoutStore(settings);
                HomeViewModel homeRef = null;
                var hostBridge = new MoonLauncher.ViewModels.Ui.Plugins.LauncherWidgetHostBridge(
                    widgetCommands,
                    () => MoonLauncher.ViewModels.Ui.Plugins.LauncherWidgetHostBridge.BuildLauncherStateJson(
                        "tui",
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
                    null,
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

                var versions = new VersionsViewModel(dispatcher, gameRepo, versionList, installService, shell, dialogs, taskService);
                var content = new ContentViewModel(
                    dispatcher,
                    new List<IContentProvider>
                    {
                        new ModrinthProvider(http, () => settings.GetBool("mirrors.mcim", true)),
                        new CurseForgeProvider(http, CurseForgeProvider.BuiltInApiKey, () => settings.GetBool("mirrors.mcim", true)),
                    },
                    gameRepo,
                    settings,
                    new ContentDownloadService(gameRepo, http, fileDownloader, settings, installService),
                    new ModpackImporter(gameRepo, fileDownloader, new CurseForgeProvider(http, CurseForgeProvider.BuiltInApiKey, () => settings.GetBool("mirrors.mcim", true)), settings),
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
                settingsViewModel.WidgetList = widgetsViewModel;
                ((MoonLauncher.Tui.Services.NavigationService)navigation).WidgetsSectionRedirect = () => settingsViewModel.SelectSection("sec-widgets");

                var multiplayerBackends = new MultiplayerBackendSelector(
                    account => null,
                    account => null);
                var easyTierRuntime = new EasyTierProcessRuntime(settings, fileDownloader);
                var scaffoldingP2p = new ScaffoldingP2pService(easyTierRuntime);
                var xboxTokenProvider = new XboxLiveTokenProvider(http);
                var xboxFriends = new XboxLiveFriendService(http, tokenProvider: xboxTokenProvider);
                var xboxPresence = new XboxLivePresenceRegistrar(http, tokenProvider: xboxTokenProvider);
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
                    gameRepo,
                    settings,
                    xboxFriends,
                    xboxPresence);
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

                home.AfterLaunchRequested = action =>
                {
                    if (string.Equals(action, "close", StringComparison.Ordinal))
                    {
                        requestShutdown();
                    }
                };

                using var window = new MainWindow(mainViewModel, accountStore);
                Application.AddTimeout(TimeSpan.FromMilliseconds(200), () =>
                {
                    accounts.NotifyRecoveryIfNeeded();
                    UpdateCleanup.ConfirmStartup();
                    string rollbackReason = UpdateCleanup.ReadRollbackReason();
                    if (!string.IsNullOrEmpty(rollbackReason))
                    {
                        var ignored = dialogs.ShowMessageAsync(
                            L.Updates.RollbackTitle,
                            string.Format(L.Updates.RollbackMessageFormat, rollbackReason));
                    }

                    return false;
                });

                if (settings.GetBool("updates.autoCheck", true))
                {
                    Application.AddTimeout(TimeSpan.FromSeconds(3), () =>
                    {
                        var ignored = CheckAutoUpdateAsync(updateFacade, dialogs, settingsViewModel, mainViewModel, requestShutdown);
                        return false;
                    });
                }

                try
                {
                    Application.Run(window);
                }
                finally
                {
                    multiplayer.Dispose();
                    versionSettings.Dispose();
                    tasks.Dispose();
                    settings.SaveNow();
                    settings.Dispose();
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
                }
            }
            finally
            {
                Application.Shutdown();
            }

            return 0;
        }

        public static void HandleUnhandledException(string source, Exception exception)
        {
            if (exception == null)
            {
                exception = new Exception(L.Ui.UnknownUnhandledException);
            }

            Log.Error("unhandled " + source + " exception: " + exception);
            if (source != "TaskScheduler" && _dialogs != null && Application.Initialized)
            {
                string message = string.Format(
                    L.Ui.UnhandledErrorFormat,
                    exception.GetType().FullName,
                    exception.Message);
                var ignored = _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, message);
            }
        }

        private static async Task CheckAutoUpdateAsync(
            CoreUpdateFacade updateFacade,
            DialogService dialogs,
            SettingsViewModel settingsViewModel,
            MainViewModel mainViewModel,
            Action requestShutdown)
        {
            try
            {
                UpdateCheckResult result = await updateFacade.CheckForUpdateAsync().ConfigureAwait(false);
                if (result == null || !result.HasUpdate || result.Artifact == null)
                {
                    return;
                }

                bool apply = await dialogs.ShowConfirmAsync(
                    UpdateDialogPrompt.BuildTitle(result),
                    UpdateDialogPrompt.BuildMessage(result)).ConfigureAwait(false);
                if (result.IsForced)
                {
                    if (apply)
                    {
                        await ApplyForcedUpdateAsync(updateFacade, dialogs, mainViewModel, result, requestShutdown).ConfigureAwait(false);
                    }
                    else
                    {
                        requestShutdown();
                    }
                }
                else if (apply)
                {
                    await settingsViewModel.ApplyUpdateConfirmedAsync(result).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("auto update check failed: " + ex);
            }
        }

        private static async Task ApplyForcedUpdateAsync(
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
                    await updateFacade.DownloadAndApplyAsync(result, progress, CancellationToken.None).ConfigureAwait(false);
                    return;
                }
                catch (Exception ex)
                {
                    Log.Error("forced update failed: " + ex);
                    bool retry = await dialogs.ShowRetryAsync(
                        L.More.ForcedUpdateTitle,
                        string.Format(L.More.UpdateFailedFormat, UpdateErrorMessage.Describe(ex)),
                        L.More.UpdateRetry).ConfigureAwait(false);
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
