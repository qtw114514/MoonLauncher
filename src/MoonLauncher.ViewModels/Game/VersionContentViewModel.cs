using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.ViewModels.Settings;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class LocalContentItemViewModel : ViewModelBase
    {
        private readonly LocalContentEntry _entry;

        public LocalContentItemViewModel(LocalContentEntry entry)
        {
            _entry = entry;
        }

        public LocalContentEntry Entry { get { return _entry; } }
        public string FileName { get { return _entry.FileName; } }
        public string DisplayName { get { return _entry.DisplayName; } }
        public bool IsDirectory { get { return _entry.IsDirectory; } }
        public LocalContentKind Kind { get { return _entry.Kind; } }
        public long Size { get { return _entry.Size; } }
        public bool Enabled { get { return _entry.Enabled; } }
        public string SizeText { get { return FormatSize(_entry.Size); } }
        public string StatusText { get { return Enabled ? L.VersionSettings.EnabledStatus : L.VersionSettings.DisabledStatus; } }
        public string ToggleLabel { get { return Enabled ? L.ContentUi.Disable : L.ContentUi.Enable; } }
        public byte[] Icon { get { return _entry.Icon; } }
        public bool HasIcon { get { return _entry.Icon != null && _entry.Icon.Length > 0; } }

        public string KindLabel
        {
            get
            {
                if (Kind == LocalContentKind.ShaderPack)
                {
                    return L.VersionSettings.ShaderPackType;
                }

                return Kind == LocalContentKind.ResourcePack ? L.VersionSettings.ResourcePackType : L.VersionSettings.Mods;
            }
        }

        public void RefreshLocalization()
        {
            RaisePropertyChanged("SizeText");
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("ToggleLabel");
            RaisePropertyChanged("KindLabel");
        }

        internal static string FormatSize(long bytes)
        {
            if (bytes < 1024)
            {
                return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            }

            double kb = bytes / 1024.0;
            if (kb < 1024)
            {
                return kb.ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            }

            double mb = kb / 1024.0;
            if (mb < 1024)
            {
                return mb.ToString("0.##", CultureInfo.InvariantCulture) + " MB";
            }

            return (mb / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        }
    }

    public sealed class RendererItemViewModel : ViewModelBase
    {
        private readonly RendererKind _kind;
        private LocalContentEntry _entry;

        public RendererItemViewModel(RendererKind kind)
        {
            _kind = kind;
        }

        public RendererKind Kind { get { return _kind; } }
        internal LocalContentEntry Entry { get { return _entry; } }
        public string Name { get { return _kind.ToString(); } }
        public bool IsInstalled { get { return _entry != null; } }
        public bool IsEnabled { get { return _entry != null && _entry.Enabled; } }
        public string FileName { get { return _entry == null ? string.Empty : _entry.FileName; } }
        public bool CanToggle { get { return IsInstalled; } }
        public string StatusText
        {
            get
            {
                if (!IsInstalled)
                {
                    return L.VersionSettings.NotInstalled;
                }

                return IsEnabled ? L.VersionSettings.EnabledStatus : L.VersionSettings.DisabledStatus;
            }
        }

        public string ActionLabel { get { return IsEnabled ? L.ContentUi.Disable : L.ContentUi.Enable; } }

        internal void Update(LocalContentEntry entry)
        {
            _entry = entry;
            RaisePropertyChanged("IsInstalled");
            RaisePropertyChanged("IsEnabled");
            RaisePropertyChanged("FileName");
            RaisePropertyChanged("CanToggle");
            RefreshLocalization();
        }

        public void RefreshLocalization()
        {
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("ActionLabel");
        }
    }

    // 版本设置页的轻量本地内容 VM：不依赖在线 ContentViewModel，也不直接订阅全局语言事件
    public sealed class VersionContentViewModel : ViewModelBase
    {
        private const string PackFilterAll = "all";
        private const string PackFilterResource = "resourcepacks";
        private const string PackFilterShader = "shaderpacks";

        private readonly IUiDispatcher _dispatcher;
        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;
        private readonly IDialogService _dialogs;
        private readonly IShellService _shell;
        private readonly LocalContentService _service;
        private readonly IList<SettingOption> _packFilterOptions;
        private readonly List<LocalContentItemViewModel> _allMods = new List<LocalContentItemViewModel>();
        private readonly List<LocalContentItemViewModel> _allPacks = new List<LocalContentItemViewModel>();

        private string _versionId;
        private string _isolation;
        private VersionLoader _loader;
        private string _modsDir;
        private string _resourcePacksDir;
        private string _shaderPacksDir;
        private int _refreshGeneration;
        private string _modSearchText = string.Empty;
        private string _packSearchText = string.Empty;
        private string _packFilter = PackFilterAll;
        private bool _isLoadingMods;
        private bool _isLoadingPacks;
        private bool _isLoadingRenderers;
        private string _modsError;
        private string _packsError;
        private string _renderersError;

        public VersionContentViewModel(
            IUiDispatcher dispatcher,
            GameRepo repo,
            CoreSettings settings,
            IDialogService dialogs,
            IShellService shell = null,
            LocalContentService service = null)
        {
            if (dispatcher == null) throw new ArgumentNullException("dispatcher");
            if (repo == null) throw new ArgumentNullException("repo");
            if (dialogs == null) throw new ArgumentNullException("dialogs");

            _dispatcher = dispatcher;
            _repo = repo;
            _settings = settings;
            _dialogs = dialogs;
            _shell = shell;
            _service = service ?? new LocalContentService();

            Mods = new ObservableCollection<LocalContentItemViewModel>();
            Packs = new ObservableCollection<LocalContentItemViewModel>();
            Renderers = new ObservableCollection<RendererItemViewModel>
            {
                new RendererItemViewModel(RendererKind.Sodium),
                new RendererItemViewModel(RendererKind.Iris),
                new RendererItemViewModel(RendererKind.OptiFine),
            };

            _packFilterOptions = new List<SettingOption>
            {
                new SettingOption(PackFilterAll, () => L.VersionSettings.AllPackTypes),
                new SettingOption(PackFilterResource, () => L.VersionSettings.ResourcePackType),
                new SettingOption(PackFilterShader, () => L.VersionSettings.ShaderPackType),
            };
            _packFilterOptions[0].IsSelected = true;

            RefreshCommand = new AsyncRelayCommand(RefreshAllAsync, () => HasVersion);
            ToggleModCommand = new AsyncRelayCommand(
                parameter => ToggleItemAsync(parameter as LocalContentItemViewModel, true),
                parameter => parameter is LocalContentItemViewModel);
            DeleteModCommand = new AsyncRelayCommand(
                parameter => DeleteItemAsync(parameter as LocalContentItemViewModel, true),
                parameter => parameter is LocalContentItemViewModel);
            TogglePackCommand = new AsyncRelayCommand(
                parameter => ToggleItemAsync(parameter as LocalContentItemViewModel, false),
                parameter => parameter is LocalContentItemViewModel);
            DeletePackCommand = new AsyncRelayCommand(
                parameter => DeleteItemAsync(parameter as LocalContentItemViewModel, false),
                parameter => parameter is LocalContentItemViewModel);
            ToggleRendererCommand = new AsyncRelayCommand(
                parameter => ToggleRendererAsync(parameter as RendererItemViewModel),
                parameter => parameter is RendererItemViewModel && ((RendererItemViewModel)parameter).IsInstalled);
            OpenModsFolderCommand = new RelayCommand(() => OpenFolder(_modsDir), () => _shell != null && HasVersion);
            OpenResourcePacksFolderCommand = new RelayCommand(() => OpenFolder(_resourcePacksDir), () => _shell != null && HasVersion);
            OpenShaderPacksFolderCommand = new RelayCommand(() => OpenFolder(_shaderPacksDir), () => _shell != null && HasVersion);
        }

        public ObservableCollection<LocalContentItemViewModel> Mods { get; private set; }
        public ObservableCollection<LocalContentItemViewModel> Packs { get; private set; }
        public ObservableCollection<RendererItemViewModel> Renderers { get; private set; }
        public IList<SettingOption> PackFilterOptions { get { return _packFilterOptions; } }

        public AsyncRelayCommand RefreshCommand { get; private set; }
        public AsyncRelayCommand ToggleModCommand { get; private set; }
        public AsyncRelayCommand DeleteModCommand { get; private set; }
        public AsyncRelayCommand TogglePackCommand { get; private set; }
        public AsyncRelayCommand DeletePackCommand { get; private set; }
        public AsyncRelayCommand ToggleRendererCommand { get; private set; }
        public RelayCommand OpenModsFolderCommand { get; private set; }
        public RelayCommand OpenResourcePacksFolderCommand { get; private set; }
        public RelayCommand OpenShaderPacksFolderCommand { get; private set; }

        public Action<string> ToastRequested { get; set; }

        public bool HasVersion { get { return !string.IsNullOrEmpty(_versionId); } }
        public string ModsDirectory { get { return _modsDir ?? string.Empty; } }
        public string ResourcePacksDirectory { get { return _resourcePacksDir ?? string.Empty; } }
        public string ShaderPacksDirectory { get { return _shaderPacksDir ?? string.Empty; } }

        public string ModSearchText
        {
            get { return _modSearchText; }
            set
            {
                value = value ?? string.Empty;
                if (_modSearchText == value)
                {
                    return;
                }

                _modSearchText = value;
                RaisePropertyChanged("ModSearchText");
                ApplyModFilter();
            }
        }

        public string PackSearchText
        {
            get { return _packSearchText; }
            set
            {
                value = value ?? string.Empty;
                if (_packSearchText == value)
                {
                    return;
                }

                _packSearchText = value;
                RaisePropertyChanged("PackSearchText");
                ApplyPackFilter();
            }
        }

        public string PackFilter
        {
            get { return _packFilter; }
            set
            {
                string normalized = value == PackFilterResource || value == PackFilterShader ? value : PackFilterAll;
                if (_packFilter == normalized)
                {
                    return;
                }

                _packFilter = normalized;
                for (int i = 0; i < _packFilterOptions.Count; i++)
                {
                    _packFilterOptions[i].IsSelected = string.Equals(_packFilterOptions[i].Value, normalized, StringComparison.Ordinal);
                }

                RaisePropertyChanged("PackFilter");
                ApplyPackFilter();
            }
        }

        public SettingOption SelectedPackFilterOption
        {
            get { return FindPackFilterOption(PackFilter); }
            set
            {
                if (value != null)
                {
                    PackFilter = value.Value;
                }
            }
        }

        public bool IsLoadingMods
        {
            get { return _isLoadingMods; }
            private set
            {
                if (_isLoadingMods == value) return;
                _isLoadingMods = value;
                RaisePropertyChanged("IsLoadingMods");
                RaiseEmptyStates();
            }
        }

        public bool IsLoadingPacks
        {
            get { return _isLoadingPacks; }
            private set
            {
                if (_isLoadingPacks == value) return;
                _isLoadingPacks = value;
                RaisePropertyChanged("IsLoadingPacks");
                RaiseEmptyStates();
            }
        }

        public bool IsLoadingRenderers
        {
            get { return _isLoadingRenderers; }
            private set
            {
                if (_isLoadingRenderers == value) return;
                _isLoadingRenderers = value;
                RaisePropertyChanged("IsLoadingRenderers");
            }
        }

        public string ModsError
        {
            get { return _modsError ?? string.Empty; }
            private set
            {
                _modsError = value;
                RaisePropertyChanged("ModsError");
                RaisePropertyChanged("HasModsError");
                RaiseEmptyStates();
            }
        }

        public string PacksError
        {
            get { return _packsError ?? string.Empty; }
            private set
            {
                _packsError = value;
                RaisePropertyChanged("PacksError");
                RaisePropertyChanged("HasPacksError");
                RaiseEmptyStates();
            }
        }

        public string RenderersError
        {
            get { return _renderersError ?? string.Empty; }
            private set
            {
                _renderersError = value;
                RaisePropertyChanged("RenderersError");
                RaisePropertyChanged("HasRenderersError");
            }
        }

        public bool HasModsError { get { return !string.IsNullOrEmpty(_modsError); } }
        public bool HasPacksError { get { return !string.IsNullOrEmpty(_packsError); } }
        public bool HasRenderersError { get { return !string.IsNullOrEmpty(_renderersError); } }
        public bool IsModsEmpty { get { return !IsLoadingMods && !HasModsError && Mods.Count == 0; } }
        public bool IsPacksEmpty { get { return !IsLoadingPacks && !HasPacksError && Packs.Count == 0; } }

        public string ModsEmptyText
        {
            get { return string.IsNullOrWhiteSpace(ModSearchText) ? L.VersionSettings.NoMods : L.VersionSettings.NoMatchingItems; }
        }

        public string PacksEmptyText
        {
            get
            {
                return string.IsNullOrWhiteSpace(PackSearchText) && PackFilter == PackFilterAll
                    ? L.VersionSettings.NoPacks
                    : L.VersionSettings.NoMatchingItems;
            }
        }

        public string LoadingText { get { return L.ContentUi.Loading; } }
        public string EnableLabel { get { return L.ContentUi.Enable; } }
        public string DisableLabel { get { return L.ContentUi.Disable; } }
        public string DeleteLabel { get { return L.ContentUi.Delete; } }
        public string ModsLead { get { return L.VersionSettings.ModsLead; } }
        public string PacksLead { get { return L.VersionSettings.PacksLead; } }
        public string SearchModsPlaceholder { get { return L.VersionSettings.SearchModsPlaceholder; } }
        public string SearchPacksPlaceholder { get { return L.VersionSettings.SearchPacksPlaceholder; } }
        public string RefreshLabel { get { return L.VersionSettings.Refresh; } }
        public string OpenModsFolderLabel { get { return L.VersionSettings.OpenModsFolder; } }
        public string OpenResourcePacksFolderLabel { get { return L.VersionSettings.OpenResourcePacksFolder; } }
        public string OpenShaderPacksFolderLabel { get { return L.VersionSettings.OpenShaderPacksFolder; } }
        public string FolderBadge { get { return L.VersionSettings.FolderBadge; } }
        public string RenderersTitle { get { return L.VersionSettings.RenderersTitle; } }
        public string RenderersLead { get { return L.VersionSettings.RenderersLead; } }

        public void SetTarget(string versionId, string isolation, VersionLoader loader, bool force = false)
        {
            if (!force
                && string.Equals(_versionId, versionId, PlatformInfo.PathComparison)
                && string.Equals(_isolation, isolation, StringComparison.Ordinal)
                && _loader == loader)
            {
                return;
            }

            _versionId = string.IsNullOrWhiteSpace(versionId) ? null : versionId;
            _isolation = isolation;
            _loader = loader;
            if (_versionId == null)
            {
                _modsDir = null;
                _resourcePacksDir = null;
                _shaderPacksDir = null;
            }
            else
            {
                VersionLoader effectiveLoader = ContentDirResolver.DetectLoader(_repo, _versionId, loader);
                string effectiveIsolation = string.IsNullOrWhiteSpace(isolation)
                    ? ContentDirResolver.ResolveIsolation(_repo, _settings, _versionId)
                    : isolation;
                string gameDir = ContentDirs.GetGameDir(_repo, _versionId, effectiveLoader, effectiveIsolation);
                _modsDir = Path.Combine(gameDir, "mods");
                _resourcePacksDir = Path.Combine(gameDir, "resourcepacks");
                _shaderPacksDir = Path.Combine(gameDir, "shaderpacks");
            }

            RaisePropertyChanged("HasVersion");
            RaisePropertyChanged("ModsDirectory");
            RaisePropertyChanged("ResourcePacksDirectory");
            RaisePropertyChanged("ShaderPacksDirectory");
            RefreshCommand.RaiseCanExecuteChanged();
            OpenModsFolderCommand.RaiseCanExecuteChanged();
            OpenResourcePacksFolderCommand.RaiseCanExecuteChanged();
            OpenShaderPacksFolderCommand.RaiseCanExecuteChanged();

            var ignored = RefreshAllAsync();
        }

        public async Task RefreshAllAsync()
        {
            int generation = ++_refreshGeneration;
            string versionId = _versionId;
            string modsDir = _modsDir;
            string resourcePacksDir = _resourcePacksDir;
            string shaderPacksDir = _shaderPacksDir;

            if (string.IsNullOrEmpty(versionId))
            {
                _allMods.Clear();
                _allPacks.Clear();
                Mods.Clear();
                Packs.Clear();
                UpdateRenderers(new List<RendererInstallation>());
                IsLoadingMods = false;
                IsLoadingPacks = false;
                IsLoadingRenderers = false;
                ModsError = null;
                PacksError = null;
                RenderersError = null;
                return;
            }

            IsLoadingMods = true;
            IsLoadingPacks = true;
            IsLoadingRenderers = true;
            ModsError = null;
            PacksError = null;
            RenderersError = null;

            try
            {
                List<LocalContentEntry> mods = await Task.Run(() => _service.ScanMods(modsDir)).ConfigureAwait(true);
                List<RendererInstallation> renderers = await Task.Run(() => RendererDetector.Detect(modsDir)).ConfigureAwait(true);
                List<LocalContentEntry> resourcePacks = await Task.Run(() => _service.ScanPacks(resourcePacksDir, LocalContentKind.ResourcePack)).ConfigureAwait(true);
                List<LocalContentEntry> shaderPacks = await Task.Run(() => _service.ScanPacks(shaderPacksDir, LocalContentKind.ShaderPack)).ConfigureAwait(true);

                if (generation != _refreshGeneration)
                {
                    return;
                }

                _allMods.Clear();
                foreach (LocalContentEntry entry in mods)
                {
                    _allMods.Add(new LocalContentItemViewModel(entry));
                }

                _allPacks.Clear();
                foreach (LocalContentEntry entry in resourcePacks)
                {
                    _allPacks.Add(new LocalContentItemViewModel(entry));
                }

                foreach (LocalContentEntry entry in shaderPacks)
                {
                    _allPacks.Add(new LocalContentItemViewModel(entry));
                }

                ApplyModFilter();
                ApplyPackFilter();
                UpdateRenderers(renderers);
            }
            catch (Exception ex)
            {
                if (generation != _refreshGeneration)
                {
                    return;
                }

                ModsError = ex.Message;
                PacksError = ex.Message;
                RenderersError = ex.Message;
            }
            finally
            {
                if (generation == _refreshGeneration)
                {
                    IsLoadingMods = false;
                    IsLoadingPacks = false;
                    IsLoadingRenderers = false;
                }
            }
        }

        public void RefreshLocalized()
        {
            foreach (SettingOption option in _packFilterOptions)
            {
                option.RefreshLabel();
            }

            foreach (LocalContentItemViewModel item in _allMods)
            {
                item.RefreshLocalization();
            }

            foreach (LocalContentItemViewModel item in _allPacks)
            {
                item.RefreshLocalization();
            }

            foreach (RendererItemViewModel renderer in Renderers)
            {
                renderer.RefreshLocalization();
            }

            RaisePropertyChanged("LoadingText");
            RaisePropertyChanged("EnableLabel");
            RaisePropertyChanged("DisableLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("ModsLead");
            RaisePropertyChanged("PacksLead");
            RaisePropertyChanged("SearchModsPlaceholder");
            RaisePropertyChanged("SearchPacksPlaceholder");
            RaisePropertyChanged("RefreshLabel");
            RaisePropertyChanged("OpenModsFolderLabel");
            RaisePropertyChanged("OpenResourcePacksFolderLabel");
            RaisePropertyChanged("OpenShaderPacksFolderLabel");
            RaisePropertyChanged("FolderBadge");
            RaisePropertyChanged("RenderersTitle");
            RaisePropertyChanged("RenderersLead");
            RaisePropertyChanged("ModsEmptyText");
            RaisePropertyChanged("PacksEmptyText");
        }

        private async Task ToggleItemAsync(LocalContentItemViewModel item, bool isMod)
        {
            if (item == null)
            {
                return;
            }

            string targetVersion = _versionId;
            try
            {
                await Task.Run(() => _service.SetEnabled(item.Entry, !item.Entry.Enabled)).ConfigureAwait(true);
                if (string.Equals(targetVersion, _versionId, StringComparison.Ordinal))
                {
                    await RefreshAllAsync().ConfigureAwait(true);
                }

                Notify(string.Format("{0}: {1}", item.FileName, item.Enabled ? L.VersionSettings.EnabledStatus : L.VersionSettings.DisabledStatus));
            }
            catch (Exception ex)
            {
                if (isMod) ModsError = ex.Message;
                else PacksError = ex.Message;
                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(true);
            }
        }

        private async Task DeleteItemAsync(LocalContentItemViewModel item, bool isMod)
        {
            if (item == null)
            {
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(
                L.VersionSettings.DeleteContentTitle,
                string.Format(L.VersionSettings.DeleteContentConfirmFormat, item.FileName)).ConfigureAwait(true);
            if (!confirmed)
            {
                return;
            }

            try
            {
                await Task.Run(() => _service.Delete(item.Entry)).ConfigureAwait(true);
                if (isMod) ModsError = null;
                else PacksError = null;
                await RefreshAllAsync().ConfigureAwait(true);
                Notify(string.Format("{0}: {1}", item.FileName, L.ContentUi.Delete));
            }
            catch (Exception ex)
            {
                if (isMod) ModsError = ex.Message;
                else PacksError = ex.Message;
                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(true);
            }
        }

        private async Task ToggleRendererAsync(RendererItemViewModel renderer)
        {
            if (renderer == null || renderer.Entry == null)
            {
                return;
            }

            await ToggleItemAsync(new LocalContentItemViewModel(renderer.Entry), true).ConfigureAwait(true);
        }

        private void UpdateRenderers(List<RendererInstallation> installations)
        {
            foreach (RendererItemViewModel renderer in Renderers)
            {
                LocalContentEntry match = null;
                for (int i = 0; i < installations.Count; i++)
                {
                    if (installations[i].Kind == renderer.Kind)
                    {
                        match = installations[i].Entry;
                        break;
                    }
                }

                renderer.Update(match);
                ToggleRendererCommand.RaiseCanExecuteChanged();
            }
        }

        private void ApplyModFilter()
        {
            Mods.Clear();
            foreach (LocalContentItemViewModel item in _allMods)
            {
                if (MatchesSearch(item, ModSearchText))
                {
                    Mods.Add(item);
                }
            }

            RaisePropertyChanged("Mods");
            RaiseEmptyStates();
        }

        private void ApplyPackFilter()
        {
            Packs.Clear();
            foreach (LocalContentItemViewModel item in _allPacks)
            {
                if (PackFilter == PackFilterResource && item.Kind != LocalContentKind.ResourcePack)
                {
                    continue;
                }

                if (PackFilter == PackFilterShader && item.Kind != LocalContentKind.ShaderPack)
                {
                    continue;
                }

                if (MatchesSearch(item, PackSearchText))
                {
                    Packs.Add(item);
                }
            }

            RaisePropertyChanged("Packs");
            RaiseEmptyStates();
        }

        private void RaiseEmptyStates()
        {
            RaisePropertyChanged("IsModsEmpty");
            RaisePropertyChanged("IsPacksEmpty");
            RaisePropertyChanged("ModsEmptyText");
            RaisePropertyChanged("PacksEmptyText");
        }

        private static bool MatchesSearch(LocalContentItemViewModel item, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return true;
            }

            return item.DisplayName.IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0
                || item.FileName.IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private SettingOption FindPackFilterOption(string value)
        {
            foreach (SettingOption option in _packFilterOptions)
            {
                if (string.Equals(option.Value, value, StringComparison.Ordinal))
                {
                    return option;
                }
            }

            return _packFilterOptions[0];
        }

        private void OpenFolder(string path)
        {
            if (_shell == null || string.IsNullOrEmpty(path))
            {
                return;
            }

            Directory.CreateDirectory(path);
            _shell.OpenFolder(path);
        }

        private void Notify(string message)
        {
            var handler = ToastRequested;
            if (handler != null && !string.IsNullOrEmpty(message))
            {
                handler(message);
            }
        }
    }
}
