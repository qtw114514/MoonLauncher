using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private IList<JavaRuntimeOption> _javaRuntimes;
        private string _jvmArguments;
        private string _gameArguments;
        private bool _bmclapiEnabled;
        private bool _mcimEnabled;
        private string _updateSources;
        private List<SettingOption> _javaDownloadSources;
        private SettingOption _selectedJavaDownloadSource;
        private List<SettingOption> _javaDownloadVersions;
        private SettingOption _selectedJavaDownloadVersion;

        public IList<JavaRuntimeOption> JavaRuntimes
        {
            get { return _javaRuntimes; }
            private set
            {
                _javaRuntimes = value ?? new List<JavaRuntimeOption>();
                RaisePropertyChanged("JavaRuntimeItems");
                RaisePropertyChanged("JavaRuntimes");
            }
        }

        public string JvmArguments
        {
            get { return _jvmArguments; }
            set
            {
                value = value ?? string.Empty;
                if (_jvmArguments == value)
                {
                    return;
                }

                _jvmArguments = value;
                RaisePropertyChanged("JvmArguments");
                RaisePropertyChanged("JvmArgs");
                _settings.Set("launch.jvmArgs", value);
            }
        }

        public string JvmArgs
        {
            get { return JvmArguments; }
            set { JvmArguments = value; }
        }

        public string GameArguments
        {
            get { return _gameArguments; }
            set
            {
                value = value ?? string.Empty;
                if (_gameArguments == value)
                {
                    return;
                }

                _gameArguments = value;
                RaisePropertyChanged("GameArguments");
                RaisePropertyChanged("GameArgs");
                _settings.Set("launch.gameArgs", value);
            }
        }

        public string GameArgs
        {
            get { return GameArguments; }
            set { GameArguments = value; }
        }

        public bool BmclapiEnabled
        {
            get { return _bmclapiEnabled; }
            set
            {
                if (_bmclapiEnabled == value)
                {
                    return;
                }

                _bmclapiEnabled = value;
                RaisePropertyChanged("BmclapiEnabled");
                _settings.Set("mirrors.bmclapi", value);
            }
        }

        public bool McimEnabled
        {
            get { return _mcimEnabled; }
            set
            {
                if (_mcimEnabled == value)
                {
                    return;
                }

                _mcimEnabled = value;
                RaisePropertyChanged("McimEnabled");
                _settings.Set("mirrors.mcim", value);
            }
        }

        public string UpdateSources
        {
            get { return _updateSources; }
            set
            {
                value = value ?? string.Empty;
                if (_updateSources == value)
                {
                    return;
                }

                _updateSources = value;
                RaisePropertyChanged("UpdateSources");
                RaisePropertyChanged("ExtraUpdateSources");
                _settings.Set("updates.sources", value);
            }
        }

        public string ExtraUpdateSources
        {
            get { return UpdateSources; }
            set { UpdateSources = value; }
        }

        public RelayCommand RestoreAutomaticJavaCommand { get; private set; }

        public AsyncRelayCommand ScanJavaCommand { get; private set; }

        public AsyncRelayCommand AddJavaCommand { get; private set; }

        public AsyncRelayCommand DownloadJavaCommand { get; private set; }

        public RelayCommand ResetArgumentsCommand { get; private set; }

        public string RestoreAutomaticJavaText { get { return L.SettingsUi.RestoreAutomaticJava; } }
        public string ScanJavaText { get { return L.SettingsUi.ScanJava; } }
        public string AddJavaText { get { return L.SettingsUi.AddJava; } }
        public string DownloadJavaText { get { return L.SettingsUi.DownloadJava; } }
        public string JavaDownloadSourceLabel { get { return L.SettingsUi.JavaDownloadSource; } }
        public string JavaDownloadVersionLabel { get { return L.SettingsUi.JavaDownloadVersion; } }
        public IList<SettingOption> JavaDownloadSources { get { return _javaDownloadSources; } }
        public IList<SettingOption> JavaDownloadVersions { get { return _javaDownloadVersions; } }

        public SettingOption SelectedJavaDownloadSource
        {
            get { return _selectedJavaDownloadSource; }
            set
            {
                if (value == null || ReferenceEquals(_selectedJavaDownloadSource, value))
                {
                    return;
                }

                _selectedJavaDownloadSource = value;
                RaisePropertyChanged("SelectedJavaDownloadSource");
            }
        }

        public SettingOption SelectedJavaDownloadVersion
        {
            get { return _selectedJavaDownloadVersion; }
            set
            {
                if (value == null || ReferenceEquals(_selectedJavaDownloadVersion, value))
                {
                    return;
                }

                _selectedJavaDownloadVersion = value;
                RaisePropertyChanged("SelectedJavaDownloadVersion");
            }
        }
        public string GlobalJavaLabel { get { return L.SettingsUi.GlobalJava; } }
        public string JvmArgumentsLabel { get { return L.SettingsUi.JvmArguments; } }
        public string GameArgumentsLabel { get { return L.SettingsUi.GameArguments; } }
        public string ResetArgumentsText { get { return L.SettingsUi.ResetArguments; } }
        public string BmclapiLabel { get { return L.SettingsUi.Bmclapi; } }
        public string McimLabel { get { return L.SettingsUi.Mcim; } }
        public string UpdateSourcesLabel { get { return L.SettingsUi.UpdateSources; } }

        public async Task ScanJavaAsync()
        {
            if (_java == null)
            {
                return;
            }

            try
            {
                IList<JavaRuntimeOption> runtimes = await _java.ScanJavaAsync().ConfigureAwait(false);
                await RunOnUiAsync(() =>
                {
                    ReplaceJavaRuntimes(runtimes);
                    SetOperationFailed(false);
                }).ConfigureAwait(false);
            }
            catch (Exception)
            {
                await RunOnUiAsync(() => SetOperationFailed(true)).ConfigureAwait(false);
            }
        }

        public async Task AddJavaAsync()
        {
            if (_filePicker == null)
            {
                return;
            }

            try
            {
                string directory = await _filePicker.PickFolderAsync().ConfigureAwait(false);
                if (string.IsNullOrEmpty(directory))
                {
                    return;
                }

                MoonLauncher.Core.Game.JavaRuntimeOption runtime = await MoonLauncher.Core.Game.JavaManager.ResolveInstallDirectoryAsync(directory).ConfigureAwait(false);
                if (runtime == null)
                {
                    await RunOnUiAsync(() => SetOperationFailed(true)).ConfigureAwait(false);
                    if (_dialogs != null)
                    {
                        await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, string.Format(L.Game.JavaInstallInvalid, directory)).ConfigureAwait(false);
                    }

                    return;
                }

                await RunOnUiAsync(() =>
                {
                    AddJavaRuntime(new JavaRuntimeOption(runtime.Name, runtime.Path));
                    JavaPath = runtime.Path;
                    SetOperationFailed(false);
                }).ConfigureAwait(false);
            }
            catch (Exception)
            {
                await RunOnUiAsync(() => SetOperationFailed(true)).ConfigureAwait(false);
            }
        }

        public async Task DownloadJavaAsync()
        {
            if (_java == null)
            {
                return;
            }

            try
            {
                int major;
                if (!int.TryParse(_selectedJavaDownloadVersion == null ? null : _selectedJavaDownloadVersion.Value, out major) || major <= 0)
                {
                    major = 21;
                }

                string vendor = _selectedJavaDownloadSource == null ? "zulu" : _selectedJavaDownloadSource.Value;
                JavaRuntimeOption runtime = await _java.DownloadJavaAsync(vendor, major).ConfigureAwait(false);
                if (runtime == null || string.IsNullOrEmpty(runtime.Path))
                {
                    await RunOnUiAsync(() => SetOperationFailed(true)).ConfigureAwait(false);
                    return;
                }

                await RunOnUiAsync(() =>
                {
                    AddJavaRuntime(runtime);
                    JavaPath = runtime.Path;
                    SetOperationFailed(false);
                }).ConfigureAwait(false);
            }
            catch (Exception)
            {
                SetOperationFailed(true);
            }
        }

        private void InitializeAdvancedSettings()
        {
            _jvmArguments = _settings.GetString("launch.jvmArgs", string.Empty);
            _gameArguments = _settings.GetString("launch.gameArgs", string.Empty);
            _bmclapiEnabled = _settings.GetBool("mirrors.bmclapi", true);
            _mcimEnabled = _settings.GetBool("mirrors.mcim", true);
            _updateSources = _settings.GetString("updates.sources", string.Empty);
            _javaDownloadSources = new List<SettingOption>
            {
                new SettingOption("zulu", () => "Azul Zulu"),
                new SettingOption("mojang", () => "Mojang"),
            };
            _selectedJavaDownloadSource = _javaDownloadSources[0];
            _javaDownloadVersions = new List<SettingOption>
            {
                new SettingOption("21", () => "Java 21"),
                new SettingOption("17", () => "Java 17"),
                new SettingOption("8", () => "Java 8"),
            };
            _selectedJavaDownloadVersion = _javaDownloadVersions[0];
            ReplaceJavaRuntimes(null);

            RestoreAutomaticJavaCommand = new RelayCommand(() => JavaPath = string.Empty, null);
            ScanJavaCommand = new AsyncRelayCommand(ScanJavaAsync, () => _java != null);
            AddJavaCommand = new AsyncRelayCommand(AddJavaAsync, () => _filePicker != null);
            DownloadJavaCommand = new AsyncRelayCommand(DownloadJavaAsync, () => _java != null);
            ResetArgumentsCommand = new RelayCommand(() =>
            {
                JvmArguments = string.Empty;
                GameArguments = string.Empty;
            }, null);
        }

        private void ReplaceJavaRuntimes(IList<JavaRuntimeOption> runtimes)
        {
            var options = new List<JavaRuntimeOption>
            {
                new JavaRuntimeOption(L.SettingsUi.AutomaticJava, string.Empty),
            };
            bool hasCurrent = string.IsNullOrEmpty(JavaPath);
            if (runtimes != null)
            {
                foreach (JavaRuntimeOption runtime in runtimes)
                {
                    if (runtime != null && !string.IsNullOrEmpty(runtime.Path))
                    {
                        options.Add(runtime);
                        if (string.Equals(runtime.Path, JavaPath, StringComparison.Ordinal))
                        {
                            hasCurrent = true;
                        }
                    }
                }
            }

            if (!hasCurrent)
            {
                options.Add(new JavaRuntimeOption(JavaPath, JavaPath));
            }

            JavaRuntimes = options;
            RaisePropertyChanged("SelectedJavaRuntime");
        }

        private void AddJavaRuntime(JavaRuntimeOption runtime)
        {
            var runtimes = new List<JavaRuntimeOption>(JavaRuntimes);
            for (int i = 1; i < runtimes.Count; i++)
            {
                if (string.Equals(runtimes[i].Path, runtime.Path, StringComparison.Ordinal))
                {
                    runtimes[i] = runtime;
                    JavaRuntimes = runtimes;
                    return;
                }
            }

            runtimes.Add(runtime);
            JavaRuntimes = runtimes;
        }

        private void RefreshAdvancedLabels()
        {
            RaisePropertyChanged("RestoreAutomaticJavaText");
            RaisePropertyChanged("ScanJavaText");
            RaisePropertyChanged("AddJavaText");
            RaisePropertyChanged("DownloadJavaText");
            RaisePropertyChanged("JavaDownloadSourceLabel");
            RaisePropertyChanged("JavaDownloadVersionLabel");
            RefreshOptionLabels(_javaDownloadSources);
            RefreshOptionLabels(_javaDownloadVersions);
            RaisePropertyChanged("GlobalJavaLabel");
            RaisePropertyChanged("JvmArgumentsLabel");
            RaisePropertyChanged("GameArgumentsLabel");
            RaisePropertyChanged("ResetArgumentsText");
            RaisePropertyChanged("BmclapiLabel");
            RaisePropertyChanged("McimLabel");
            RaisePropertyChanged("UpdateSourcesLabel");
            ReplaceJavaRuntimes(JavaRuntimes);
        }
    }
}
