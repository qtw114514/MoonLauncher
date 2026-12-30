using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Avalonia.Services;
using MoonLauncher.Avalonia.Services.Motion;
using MoonLauncher.Avalonia.Views;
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
using MoonLauncher.ViewModels.Accounts;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Multiplayer;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Plugins;
using MoonLauncher.ViewModels.Ui.Widgets;
using MoonLauncher.Plugins.L0;
using Settings = MoonLauncher.Core.Settings.Settings;
using System;
using System.Threading;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Avalonia
{
    public partial class App : Application
    {
        public static Window MainWindow { get; private set; }
        private static bool _themeUpdateQueued;
        private static int _showingUnhandledError;
        private static Dictionary<string, string> _pluginThemeTokens = new Dictionary<string, string>();

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
            var bootSettings = new MoonLauncher.Core.Settings.Settings();
            MoonLauncher.ViewModels.Ui.ThemeTokens.SetTheme(
                bootSettings.GetString("ui.theme", MoonLauncher.ViewModels.Ui.ThemeTokens.ThemeLightValue));
            string savedAccent = bootSettings.GetString("ui.accent", string.Empty);
            if (!string.IsNullOrEmpty(savedAccent))
            {
                MoonLauncher.ViewModels.Ui.ThemeTokens.TrySetAccent(savedAccent);
            }

            SyncThemeVariant();
            ThemeResources.Apply(Resources, true);

            MoonLauncher.ViewModels.Ui.ThemeTokens.ThemeChanged += OnThemeChanged;
        }

        private static void SyncThemeVariant()
        {
            if (Current == null)
            {
                return;
            }

            ThemeVariant target = ThemeTokens.CurrentTheme == ThemeTokens.ThemeLightValue
                ? ThemeVariant.Light
                : ThemeVariant.Dark;
            if (!Equals(Current.RequestedThemeVariant, target))
            {
                Current.RequestedThemeVariant = target;
            }
        }

        private static void OnThemeChanged(object sender, System.EventArgs e)
        {
            if (_themeUpdateQueued)
            {
                return;
            }

            _themeUpdateQueued = true;
            Dispatcher.UIThread.Post(() =>
            {
                _themeUpdateQueued = false;
                if (Current != null)
                {
                    SyncThemeVariant();
                    ThemeResources.Apply(Current.Resources, false);
                    ApplyPluginThemeOverrides(false);
                }
            });
        }

        private static void ApplyPluginThemeOverrides()
        {
            ApplyPluginThemeOverrides(true);
        }

        private static void ApplyPluginThemeOverrides(bool applyBaseTheme)
        {
            if (Current == null)
            {
                return;
            }

            if (applyBaseTheme)
            {
                ThemeResources.Apply(Current.Resources, false);
            }
            foreach (KeyValuePair<string, string> pair in _pluginThemeTokens)
            {
                Color color;
                if (!Color.TryParse(pair.Value, out color))
                {
                    continue;
                }

                if (pair.Key.StartsWith("Brush.", StringComparison.Ordinal) && Current.Resources.ContainsKey(pair.Key))
                {
                    Current.Resources[pair.Key] = new SolidColorBrush(color);
                }
                else if (pair.Key.StartsWith("Color.", StringComparison.Ordinal))
                {
                    Current.Resources[pair.Key] = color;
                }
            }
        }

        public override void OnFrameworkInitializationCompleted()
        {
            Dispatcher.UIThread.UnhandledException += (sender, args) =>
            {
                args.Handled = true;
                HandleUnhandledException("UI thread", args.Exception);
            };

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                MainWindow = BuildMainWindow();
                desktop.MainWindow = MainWindow;
                desktop.Exit += (sender, args) => SettingsHolder.Current.SaveNow();
            }

            base.OnFrameworkInitializationCompleted();
        }

        internal static void HandleUnhandledException(string source, Exception exception)
        {
            if (exception == null)
            {
                exception = new Exception("Unknown unhandled exception");
            }

            Log.Error("unhandled " + source + " exception: " + exception);
            if (ShouldShowUnhandledError(source, exception))
            {
                TryShowUnhandledError(exception);
            }
        }

        private static bool ShouldShowUnhandledError(string source, Exception exception)
        {
            if (source == "TaskScheduler")
            {
                return false;
            }

            return source == "UI thread"
                || source == "AppDomain"
                || exception is OutOfMemoryException
                || exception is AccessViolationException;
        }

        private static void TryShowUnhandledError(Exception exception)
        {
            try
            {
                if (!Dispatcher.UIThread.CheckAccess())
                {
                    Dispatcher.UIThread.Post(() => TryShowUnhandledError(exception));
                    return;
                }

                if (MainWindow == null || !MainWindow.IsVisible)
                {
                    return;
                }

                if (Interlocked.CompareExchange(ref _showingUnhandledError, 1, 0) != 0)
                {
                    return;
                }

                ShowUnhandledErrorAsync(exception);
            }
            catch (Exception dialogException)
            {
                Interlocked.Exchange(ref _showingUnhandledError, 0);
                System.Diagnostics.Debug.WriteLine("show unhandled error failed: " + dialogException);
            }
        }

        private static async void ShowUnhandledErrorAsync(Exception exception)
        {
            try
            {
                string message = string.Format(
                    L.Ui.UnhandledErrorFormat,
                    exception.GetType().FullName,
                    exception.Message);
                await new DialogService().ShowMessageAsync(L.Ui.ErrorTitle, message);
            }
            catch (Exception dialogException)
            {
                System.Diagnostics.Debug.WriteLine("show unhandled error failed: " + dialogException);
            }
            finally
            {
                Interlocked.Exchange(ref _showingUnhandledError, 0);
            }
        }

        private static MainWindow BuildMainWindow()
        {
            AppPaths.EnsureDirectories();
            Log.UseFile(AppPaths.LogFile);

            var settings = new Settings();
            SettingsHolder.Current = settings;
            L.UseCulture(settings.GetString("ui.language", L.FallbackCulture));

            IUiDispatcher dispatcher = new UiDispatcher();
            var http = new NetHttpClient(NetHttpClient.DefaultTimeout, settings);
            var downloader = new RacingDownloader(
                http.OpenStreamAsync,
                () => Math.Max(0, settings.GetInt("download.speedLimitKbps", 0)) * 1024);
            var fileDownloader = new Downloader(http, settings);
            var gameRepo = new GameRepo();
            var accountCipher = new MoonLauncher.Core.Accounts.PlatformAccountCipher(AppPaths.ConfigDir);
            var accountStore = new AccountStore(settings, accountCipher, Path.Combine(AppPaths.ConfigDir, "accounts.json"));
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
            var avatarService = new AvatarService(http, Path.Combine(AppPaths.ConfigDir, "avatars"));

            INavigationService navigation = new NavigationService();
            var dialogs = new DialogService();
            MoonLauncher.ViewModels.AsyncRelayCommand.UnhandledErrorHandler = ex => dialogs.ShowMessageAsync(
                L.Ui.ErrorTitle,
                string.Format(L.Ui.UnhandledErrorFormat, ex.GetType().FullName, ex.Message));
            var filePicker = new FilePickerService();
            var shell = new ShellService();
            var clipboard = new ClipboardService();
            var notifications = new NotificationService(dispatcher);
            var imageDecoder = new ImageDecoder();
            var installService = new InstallService(http, downloader, fileDownloader, AppPaths.GameDir, settings, shell.TryMoveToRecycle);
            Action requestShutdown = () => Dispatcher.UIThread.Post(() =>
            {
                var lifetime = Current == null ? null : Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
                if (lifetime != null)
                {
                    lifetime.Shutdown();
                }
            });
            var updateFacade = new CoreUpdateFacade(
                http,
                settings,
                AppPaths.ConfigDir,
                CoreUpdateFacade.CurrentVersionText,
                CoreUpdateFacade.DetectIdentity("avalonia"),
                requestShutdown);
            var javaFacade = new JavaFacadeAdapter(new JavaSettingsFacade(AppPaths.JavaDir, javaManager));
            var maintenance = new MaintenanceService(http, crashAnalyzer, AppPaths.ConfigDir);

            var taskService = new MoonLauncher.Core.Ui.Tasks.TaskService(settings);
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
            var pluginUi = new WidgetUiHostViewModel(widgetManager, widgetResources, shell, dispatcher, settings);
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
            home.ToastRequested = message => { var ignored = mainViewModel.ShowToastAsync(message); };
            pluginUi.ActionFailed += message => { var ignored = mainViewModel.ShowToastAsync(message); };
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
            var mcmodClient = new McmodIntro(http);
            var content = new ContentViewModel(
                dispatcher,
                new List<IContentProvider>
                {
                    new ModrinthProvider(http, () => settings.GetBool("mirrors.mcim", true)),
                    new CurseForgeProvider(http, () => CurseForgeProvider.BuiltInApiKey, settings),
                },
                gameRepo,
                settings,
                new ContentDownloadService(gameRepo, http, fileDownloader, settings, installService),
                new ModpackImporter(gameRepo, fileDownloader, new CurseForgeProvider(http, () => CurseForgeProvider.BuiltInApiKey, settings), settings),
                new ModpackExporter(gameRepo, new ModrinthProvider(http, () => settings.GetBool("mirrors.mcim", true)), settings),
                mcmodClient,
                filePicker,
                dialogs,
                shell,
                taskService,
                new ContentIconService(http, settings),
                imageDecoder,
                ct => versionList.FetchAsync(false, ct),
                mcmodClient.FetchChineseNameAsync,
                ModpackImporter.ReadInfo);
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

            pluginUi.Changed += (sender, args) =>
            {
                Action applyOnUi = () =>
                {
                    try
                    {
                        mainViewModel.SyncPluginPages(pluginUi.NavPages, pluginUi.Pages);
                        mainViewModel.SetPluginBackground(pluginUi.HasBackgroundImage ? pluginUi.BackgroundImageBytes : null);
                        settingsViewModel.PluginSections.Clear();
                        foreach (var section in pluginUi.SettingsSections)
                        {
                            settingsViewModel.PluginSections.Add(section);
                        }

                        _pluginThemeTokens = new Dictionary<string, string>(pluginUi.ThemeTokens);
                        ApplyPluginThemeOverrides();
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("plugin UI sync failed: " + ex);
                    }
                };
                if (!dispatcher.IsUiThread)
                {
                    dispatcher.Post(applyOnUi);
                }
                else
                {
                    applyOnUi();
                }
            };
            _ = pluginUi.ReloadAsync();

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
            ((NavigationService)navigation).WidgetsSectionRedirect = () => settingsViewModel.SelectSection("sec-widgets");

            var multiplayerBackends = new MultiplayerBackendSelector(
                account => null,
                account => null);
            var easyTierRuntime = new EasyTierProcessRuntime(settings, fileDownloader);
            var scaffoldingP2p = new ScaffoldingP2pService(easyTierRuntime);
            var xboxTokenProvider = new XboxLiveTokenProvider(http, account => accountService.Store.Save());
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
            multiplayer.OpenMultiplayerSettingsRequested = () =>
            {
                settingsViewModel.SelectSection("sec-xbox");
                navigation.NavigateTo(PageKeys.Settings);
            };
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
                    multiplayer.RefreshFriendsNow();
                }
            };
            navigation.NavigateTo(PageKeys.Home);
            var window = new MainWindow { DataContext = mainViewModel };
            bool windowClosed = false;
            bool hiddenForGame = false;
            window.Closed += (sender, args) =>
            {
                windowClosed = true;
                hiddenForGame = false;
                if (ReferenceEquals(MainWindow, window))
                {
                    MainWindow = null;
                }
            };
            window.Opened += (sender, args) =>
            {
                SmoothWheelScroll.Attach(window);
                accounts.NotifyRecoveryIfNeeded();
                window.RequestAnimationFrame(timestamp =>
                {
                    UpdateCleanup.ConfirmStartup();
                    string rollbackReason = UpdateCleanup.ReadRollbackReason();
                    if (!string.IsNullOrEmpty(rollbackReason))
                    {
                        var ignored = dialogs.ShowMessageAsync(
                            L.Updates.RollbackTitle,
                            string.Format(L.Updates.RollbackMessageFormat, rollbackReason));
                    }
                });
            };
            home.AfterLaunchRequested = action => Dispatcher.UIThread.Post(() =>
            {
                if (string.Equals(action, "close", StringComparison.Ordinal))
                {
                    hiddenForGame = false;
                    window.Close();
                }
                else if (string.Equals(action, "hide", StringComparison.Ordinal))
                {
                    hiddenForGame = true;
                    window.Hide();
                }
                else
                {
                    hiddenForGame = false;
                    if (string.Equals(action, "minimize", StringComparison.Ordinal))
                    {
                        window.WindowState = WindowState.Minimized;
                    }
                }
            });
            home.GameExited += (sender, args) => Dispatcher.UIThread.Post(() =>
            {
                if (!hiddenForGame || windowClosed)
                {
                    return;
                }

                hiddenForGame = false;
                if (!window.IsVisible)
                {
                    window.Show();
                }

                window.WindowState = WindowState.Normal;
                window.Activate();
            });
            window.Closed += (sender, args) =>
            {
                mainViewModel.Dispose();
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
                DispatcherTimer.RunOnce(async () =>
                {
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
                        settingsViewModel.NotifyBackgroundUpdateCheckFailed();
                    }
                }, TimeSpan.FromSeconds(3));
            }

            return window;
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

        private static class SettingsHolder
        {
            public static Settings Current;
        }
    }
}
