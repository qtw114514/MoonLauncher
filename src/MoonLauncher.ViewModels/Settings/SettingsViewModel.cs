using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Settings
{
    // 设置键与 Core 的消费方对齐：launch.*（JavaManager / LaunchService / ContentDirs）、accounts.*、content.*、ui.*
    public sealed partial class SettingsViewModel : LocalizedViewModelBase, ISectionAwareViewModel
    {
        private const string WebsiteUrl = "https://github.com/qtw114514/MoonLauncher";

        private readonly CoreSettings _settings;
        private readonly IShellService _shell;
        private readonly IFilePickerService _filePicker;
        private readonly IUpdateFacade _updates;
        private readonly ITaskService _tasks;
        private readonly IDialogService _dialogs;
        private readonly IJavaSettingsFacade _java;
        private readonly INavigationService _navigation;
        private readonly IList<string> _languages;
        private readonly IList<SettingOption> _languageOptions;
        private readonly IList<IsolationOption> _isolationOptions;

        private string _language;
        private int _downloadThreads;
        private string _curseForgeApiKey;
        private int _memoryMb;
        private string _javaPath;
        private string _isolation;
        private bool _fullscreen;
        private int _windowWidth;
        private int _windowHeight;

        public SettingsViewModel(IUiDispatcher dispatcher, CoreSettings settings, IShellService shell)
            : this(dispatcher, settings, shell, null, null, null)
        {
        }

        public SettingsViewModel(
            IUiDispatcher dispatcher,
            CoreSettings settings,
            IShellService shell,
            IFilePickerService filePicker,
            IUpdateFacade updates,
            IJavaSettingsFacade java,
            INavigationService navigation = null,
            AccountService accounts = null,
            IAvatarService avatarService = null,
            IImageDecoder imageDecoder = null,
            ITaskService tasks = null,
            IDialogService dialogs = null)
            : base(dispatcher)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            if (shell == null)
            {
                throw new ArgumentNullException("shell");
            }

            _settings = settings;
            _shell = shell;
            _filePicker = filePicker;
            _updates = updates;
            _tasks = tasks;
            _dialogs = dialogs;
            _java = java;
            _navigation = navigation;

            _languages = new List<string> { L.FallbackCulture, "en-US" };
            _languageOptions = new List<SettingOption>
            {
                new SettingOption(L.FallbackCulture, () => "简体中文"),
                new SettingOption("en-US", () => "English"),
            };
            _isolationOptions = new List<IsolationOption>
            {
                new IsolationOption("none", () => L.Ui.IsolationNone),
                new IsolationOption("modded", () => L.Ui.IsolationModded),
                new IsolationOption("all", () => L.Ui.IsolationAll),
            };

            _language = settings.GetString("ui.language", L.FallbackCulture);
            _downloadThreads = Math.Max(1, Math.Min(128, settings.GetInt("download.threads", 32)));
            _curseForgeApiKey = settings.GetString("content.curseforgeApiKey", string.Empty);
            _memoryMb = settings.GetInt("launch.memoryMb", 4096);
            _javaPath = settings.GetString("launch.javaPath", string.Empty);
            _isolation = settings.GetString("launch.isolation", ContentDirs.DefaultIsolation);
            _fullscreen = settings.GetBool("launch.fullscreen", false);
            _windowWidth = settings.GetInt("launch.windowWidth", 1280);
            _windowHeight = settings.GetInt("launch.windowHeight", 720);

            InitializeUiSettings(accounts, avatarService, imageDecoder);
            InitializeExtendedSettings();
            OpenWebsiteCommand = new RelayCommand(() => _shell.OpenUrl(WebsiteUrl), null);
            ManageAccountsCommand = new RelayCommand(() => _navigation?.NavigateTo(PageKeys.Accounts), () => _navigation != null);
            ChangeAccountAvatarCommand = new AsyncRelayCommand(
                ChangeAccountAvatarAsync,
                () => HasAccount && _filePicker != null && _avatarService != null && _imageDecoder != null);
            ResetAccountAvatarCommand = new RelayCommand(
                ResetAccountAvatar,
                () => HasAccount && HasCustomAvatar);
            RefreshAccountAvatarCommand = new AsyncRelayCommand(
                () => LoadAccountAvatarAsync(forceRefresh: true),
                () => HasAccount && _avatarService != null && _imageDecoder != null);
            OpenMirrorDialogCommand = new RelayCommand(OpenMirrorDialog, null);
            CloseMirrorDialogCommand = new RelayCommand(CloseMirrorDialog, null);
            ConfirmMirrorCommand = new RelayCommand(ConfirmMirror, null);
            DeleteMirrorCommand = new RelayCommand(DeleteMirror, null);
        }

        public ObservableCollection<MoonLauncher.ViewModels.Ui.Plugins.WidgetSettingsSectionViewModel> PluginSections { get; private set; } = new ObservableCollection<MoonLauncher.ViewModels.Ui.Plugins.WidgetSettingsSectionViewModel>();

        public RelayCommand OpenWebsiteCommand { get; private set; }

        public RelayCommand ManageAccountsCommand { get; private set; }
        public AsyncRelayCommand ChangeAccountAvatarCommand { get; private set; }
        public RelayCommand ResetAccountAvatarCommand { get; private set; }
        public AsyncRelayCommand RefreshAccountAvatarCommand { get; private set; }
        public RelayCommand OpenMirrorDialogCommand { get; private set; }
        public RelayCommand CloseMirrorDialogCommand { get; private set; }
        public RelayCommand ConfirmMirrorCommand { get; private set; }
        public RelayCommand DeleteMirrorCommand { get; private set; }

        public IList<string> Languages
        {
            get { return _languages; }
        }

        public IList<SettingOption> LanguageOptions
        {
            get { return _languageOptions; }
        }

        public bool IsWindowSizeEditable
        {
            get { return !_fullscreen; }
        }

        public IList<IsolationOption> IsolationOptions
        {
            get { return _isolationOptions; }
        }

        public string GeneralLabel
        {
            get { return L.Ui.SettingsGeneral; }
        }

        public string LanguageLabel
        {
            get { return L.Ui.SettingsLanguage; }
        }

        public string DownloadLabel
        {
            get { return L.Ui.SettingsDownload; }
        }

        public string ThreadsLabel
        {
            get { return L.Ui.SettingsThreads; }
        }

        public string AccountsLabel
        {
            get { return L.Ui.SettingsAccounts; }
        }

        public string CurseforgeKeyLabel
        {
            get { return L.Ui.SettingsCurseforgeKey; }
        }

        public string LaunchLabel
        {
            get { return L.Ui.SettingsLaunch; }
        }

        public string MemoryLabel
        {
            get { return L.Ui.SettingsMemory; }
        }

        public string JavaPathLabel
        {
            get { return L.Ui.SettingsJavaPath; }
        }

        public string IsolationLabel
        {
            get { return L.Ui.SettingsIsolation; }
        }

        public string FullscreenLabel
        {
            get { return L.Ui.SettingsFullscreen; }
        }

        public string WindowWidthLabel
        {
            get { return L.Ui.SettingsWindowWidth; }
        }

        public string WindowHeightLabel
        {
            get { return L.Ui.SettingsWindowHeight; }
        }

        public string AboutLabel
        {
            get { return L.Ui.SettingsAbout; }
        }

        public string VersionLabel
        {
            get { return L.Ui.SettingsVersion; }
        }

        public string WebsiteLabel
        {
            get { return L.Ui.SettingsWebsite; }
        }

        public string AppVersion
        {
            get { return typeof(SettingsViewModel).Assembly.GetName().Version.ToString(); }
        }

        public string Language
        {
            get { return _language; }
            set
            {
                if (_language == value)
                {
                    return;
                }

                _language = value;
                RaisePropertyChanged("Language");
                _settings.Set("ui.language", value);
                L.UseCulture(value);
            }
        }

        public int DownloadThreads
        {
            get { return _downloadThreads; }
            set
            {
                int clamped = Math.Max(1, Math.Min(128, value));
                if (_downloadThreads == clamped)
                {
                    return;
                }

                _downloadThreads = clamped;
                RaisePropertyChanged("DownloadThreads");
                _settings.Set("download.threads", clamped);
            }
        }

        public string CurseForgeApiKey
        {
            get { return _curseForgeApiKey; }
            set
            {
                if (_curseForgeApiKey == value)
                {
                    return;
                }

                _curseForgeApiKey = value;
                RaisePropertyChanged("CurseForgeApiKey");
                _settings.Set("content.curseforgeApiKey", value);
            }
        }

        public int MemoryMb
        {
            get { return _memoryMb; }
            set
            {
                if (_memoryMb == value)
                {
                    return;
                }

                _memoryMb = value;
                RaisePropertyChanged("MemoryMb");
                RaisePropertyChanged("MemoryText");
                _settings.Set("launch.memoryMb", value);
            }
        }

        public string JavaPath
        {
            get { return _javaPath; }
            set
            {
                if (_javaPath == value)
                {
                    return;
                }

                _javaPath = value;
                RaisePropertyChanged("JavaPath");
                RaisePropertyChanged("SelectedJavaRuntime");
                _settings.Set("launch.javaPath", value);
            }
        }

        public string Isolation
        {
            get { return _isolation; }
            set
            {
                if (_isolation == value)
                {
                    return;
                }

                _isolation = value;
                RaisePropertyChanged("Isolation");
                _settings.Set("launch.isolation", value);
            }
        }

        public bool Fullscreen
        {
            get { return _fullscreen; }
            set
            {
                if (_fullscreen == value)
                {
                    return;
                }

                _fullscreen = value;
                RaisePropertyChanged("Fullscreen");
                RaisePropertyChanged("IsWindowSizeEditable");
                _settings.Set("launch.fullscreen", value);
            }
        }

        public int WindowWidth
        {
            get { return _windowWidth; }
            set
            {
                if (_windowWidth == value)
                {
                    return;
                }

                _windowWidth = value;
                RaisePropertyChanged("WindowWidth");
                _settings.Set("launch.windowWidth", value);
            }
        }

        public int WindowHeight
        {
            get { return _windowHeight; }
            set
            {
                if (_windowHeight == value)
                {
                    return;
                }

                _windowHeight = value;
                RaisePropertyChanged("WindowHeight");
                _settings.Set("launch.windowHeight", value);
            }
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("GeneralLabel");
            RaisePropertyChanged("LanguageLabel");
            RaisePropertyChanged("DownloadLabel");
            RaisePropertyChanged("ThreadsLabel");
            RaisePropertyChanged("AccountsLabel");
            RaisePropertyChanged("CurseforgeKeyLabel");
            RaisePropertyChanged("LaunchLabel");
            RaisePropertyChanged("MemoryLabel");
            RaisePropertyChanged("JavaPathLabel");
            RaisePropertyChanged("IsolationLabel");
            RaisePropertyChanged("FullscreenLabel");
            RaisePropertyChanged("WindowWidthLabel");
            RaisePropertyChanged("WindowHeightLabel");
            RaisePropertyChanged("AboutLabel");
            RaisePropertyChanged("VersionLabel");
            RaisePropertyChanged("WebsiteLabel");
            RefreshExtendedLocalized();
        }

        // 隔离策略选项；标签经 Func 现场取词条
        public sealed class IsolationOption
        {
            private readonly Func<string> _label;

            public IsolationOption(string value, Func<string> label)
            {
                Value = value;
                _label = label;
            }

            public string Value { get; private set; }

            public string Label
            {
                get { return _label(); }
            }
        }
    }
}
