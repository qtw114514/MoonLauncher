using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Servers;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class ServerItemViewModel : ViewModelBase
    {
        private readonly ServerEntry _entry;

        public ServerItemViewModel(ServerEntry entry)
        {
            _entry = entry;
        }

        public ServerEntry Entry { get { return _entry; } }

        public string Name
        {
            get { return _entry.Name; }
            set
            {
                if (_entry.Name == (value ?? string.Empty)) return;
                _entry.Name = value ?? string.Empty;
                RaisePropertyChanged("Name");
            }
        }

        public string Address
        {
            get { return _entry.Address; }
            set
            {
                if (_entry.Address == (value ?? string.Empty)) return;
                _entry.Address = value ?? string.Empty;
                RaisePropertyChanged("Address");
            }
        }

        public bool CanMoveUp { get; internal set; }
        public bool CanMoveDown { get; internal set; }

        internal void SetMovable(bool up, bool down)
        {
            CanMoveUp = up;
            CanMoveDown = down;
            RaisePropertyChanged("CanMoveUp");
            RaisePropertyChanged("CanMoveDown");
        }

        public void RefreshLocalization()
        {
        }
    }

    // 版本设置页服务器分栏：编辑 servers.dat，新增/删除/排序/保存，保留未知 NBT 字段
    public sealed class VersionServersViewModel : ViewModelBase
    {
        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;
        private readonly IDialogService _dialogs;
        private readonly ServerListService _service;

        private string _versionId;
        private string _isolation;
        private VersionLoader _loader;
        private string _filePath;
        private ServerListDocument _document;
        private int _loadGeneration;
        private bool _isLoading;
        private bool _isSaving;
        private string _error;

        public VersionServersViewModel(
            GameRepo repo,
            CoreSettings settings,
            IDialogService dialogs,
            ServerListService service = null)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            if (dialogs == null) throw new ArgumentNullException("dialogs");

            _repo = repo;
            _settings = settings;
            _dialogs = dialogs;
            _service = service ?? new ServerListService();

            Servers = new ObservableCollection<ServerItemViewModel>();
            RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => HasVersion);
            AddCommand = new RelayCommand(Add, () => HasVersion && !IsLoading && _document != null);
            SaveCommand = new AsyncRelayCommand(SaveAsync, () => HasVersion && !IsLoading && !IsSaving && _document != null);
            DeleteCommand = new AsyncRelayCommand(DeleteAsync, parameter => parameter is ServerItemViewModel && HasVersion && !IsSaving);
            MoveUpCommand = new RelayCommand(parameter => Move(parameter as ServerItemViewModel, -1), parameter => CanMove(parameter as ServerItemViewModel, -1));
            MoveDownCommand = new RelayCommand(parameter => Move(parameter as ServerItemViewModel, 1), parameter => CanMove(parameter as ServerItemViewModel, 1));
        }

        public ObservableCollection<ServerItemViewModel> Servers { get; private set; }

        public AsyncRelayCommand RefreshCommand { get; private set; }
        public RelayCommand AddCommand { get; private set; }
        public AsyncRelayCommand SaveCommand { get; private set; }
        public AsyncRelayCommand DeleteCommand { get; private set; }
        public RelayCommand MoveUpCommand { get; private set; }
        public RelayCommand MoveDownCommand { get; private set; }

        public Action<string> ToastRequested { get; set; }

        public bool HasVersion { get { return !string.IsNullOrEmpty(_versionId); } }
        public string FilePath { get { return _filePath ?? string.Empty; } }

        public bool IsLoading
        {
            get { return _isLoading; }
            private set
            {
                if (_isLoading == value) return;
                _isLoading = value;
                RaisePropertyChanged("IsLoading");
                RaiseCommandStates();
                RaiseEmptyStates();
            }
        }

        public bool IsSaving
        {
            get { return _isSaving; }
            private set
            {
                if (_isSaving == value) return;
                _isSaving = value;
                RaisePropertyChanged("IsSaving");
                RaiseCommandStates();
            }
        }

        public string Error
        {
            get { return _error ?? string.Empty; }
            private set
            {
                _error = value;
                RaisePropertyChanged("Error");
                RaisePropertyChanged("HasError");
                RaiseEmptyStates();
            }
        }

        public bool HasError { get { return !string.IsNullOrEmpty(_error); } }
        public bool IsEmpty { get { return !IsLoading && !HasError && Servers.Count == 0; } }

        public string Lead { get { return L.VersionSettings.ServersLead; } }
        public string RefreshLabel { get { return L.VersionSettings.Refresh; } }
        public string AddLabel { get { return L.VersionSettings.AddServer; } }
        public string SaveLabel { get { return L.VersionSettings.SaveServers; } }
        public string DeleteLabel { get { return L.ContentUi.Delete; } }
        public string NamePlaceholder { get { return L.VersionSettings.ServerNamePlaceholder; } }
        public string AddressPlaceholder { get { return L.VersionSettings.ServerAddressPlaceholder; } }
        public string EmptyText { get { return L.VersionSettings.NoServers; } }
        public string MoveUpLabel { get { return L.VersionSettings.ServersMoveUp; } }
        public string MoveDownLabel { get { return L.VersionSettings.ServersMoveDown; } }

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
                _filePath = null;
            }
            else
            {
                VersionLoader effectiveLoader = ContentDirResolver.DetectLoader(_repo, _versionId, loader);
                string effectiveIsolation = string.IsNullOrWhiteSpace(isolation)
                    ? ContentDirResolver.ResolveIsolation(_repo, _settings, _versionId)
                    : isolation;
                string gameDir = ContentDirs.GetGameDir(_repo, _versionId, effectiveLoader, effectiveIsolation);
                _filePath = Path.Combine(gameDir, "servers.dat");
            }

            RaisePropertyChanged("HasVersion");
            RaisePropertyChanged("FilePath");
            var ignored = RefreshAsync();
        }

        public async Task RefreshAsync()
        {
            int generation = ++_loadGeneration;
            string filePath = _filePath;
            Servers.Clear();
            _document = null;
            RaiseEmptyStates();

            if (string.IsNullOrEmpty(_versionId) || string.IsNullOrEmpty(filePath))
            {
                IsLoading = false;
                Error = null;
                return;
            }

            IsLoading = true;
            Error = null;
            try
            {
                ServerListDocument document = await Task.Run(() => _service.Load(filePath)).ConfigureAwait(true);
                if (generation != _loadGeneration) return;

                _document = document;
                foreach (ServerEntry entry in document.Servers)
                {
                    Servers.Add(new ServerItemViewModel(entry));
                }

                UpdateMoveStates();
            }
            catch (Exception ex)
            {
                if (generation != _loadGeneration) return;
                Error = ex.Message;
            }
            finally
            {
                if (generation == _loadGeneration) IsLoading = false;
            }
        }

        public void RefreshLocalized()
        {
            RaisePropertyChanged("Lead");
            RaisePropertyChanged("RefreshLabel");
            RaisePropertyChanged("AddLabel");
            RaisePropertyChanged("SaveLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("NamePlaceholder");
            RaisePropertyChanged("AddressPlaceholder");
            RaisePropertyChanged("EmptyText");
            RaisePropertyChanged("MoveUpLabel");
            RaisePropertyChanged("MoveDownLabel");
        }

        private void Add()
        {
            if (_document == null) return;
            Error = null;
            var entry = ServerEntry.Create(string.Empty, string.Empty);
            _document.Add(entry);
            var item = new ServerItemViewModel(entry);
            Servers.Add(item);
            UpdateMoveStates();
            RaiseEmptyStates();
        }

        private async Task DeleteAsync(object parameter)
        {
            var item = parameter as ServerItemViewModel;
            var doc = _document;
            string filePath = _filePath;
            int index = item == null ? -1 : Servers.IndexOf(item);
            if (index < 0 || doc == null) return;

            bool confirmed = await _dialogs.ShowConfirmAsync(
                L.VersionSettings.DeleteServerTitle,
                string.Format(L.VersionSettings.DeleteServerConfirmFormat, string.IsNullOrWhiteSpace(item.Name) ? item.Address : item.Name)).ConfigureAwait(true);
            if (!confirmed) return;

            if (!ReferenceEquals(_document, doc) || !string.Equals(_filePath, filePath, PlatformInfo.PathComparison))
            {
                return;
            }

            int currentIndex = Servers.IndexOf(item);
            if (currentIndex < 0) return;

            Error = null;
            doc.RemoveAt(currentIndex);
            Servers.RemoveAt(currentIndex);
            UpdateMoveStates();
            RaiseEmptyStates();
        }

        private bool CanMove(ServerItemViewModel item, int delta)
        {
            if (item == null || !HasVersion || IsSaving) return false;
            int index = Servers.IndexOf(item);
            return index >= 0 && index + delta >= 0 && index + delta < Servers.Count;
        }

        private void Move(ServerItemViewModel item, int delta)
        {
            int index = item == null ? -1 : Servers.IndexOf(item);
            if (_document == null || index < 0 || !CanMove(item, delta)) return;

            if (_document.Move(index, delta))
            {
                var temp = Servers[index];
                Servers[index] = Servers[index + delta];
                Servers[index + delta] = temp;
                Error = null;
                UpdateMoveStates();
            }
        }

        private async Task SaveAsync()
        {
            var doc = _document;
            string filePath = _filePath;
            if (doc == null) return;
            string validationError;
            if (!doc.TryValidate(out validationError))
            {
                Error = validationError;
                return;
            }

            IsSaving = true;
            Error = null;
            try
            {
                await Task.Run(() => _service.Save(filePath, doc)).ConfigureAwait(true);
                Notify(L.VersionSettings.ServersSaved);
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_document, doc))
                {
                    Error = ex.Message;
                }

                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(true);
            }
            finally
            {
                IsSaving = false;
            }
        }

        private void UpdateMoveStates()
        {
            for (int i = 0; i < Servers.Count; i++)
            {
                Servers[i].SetMovable(i > 0, i < Servers.Count - 1);
            }

            RaiseCommandStates();
        }

        private void RaiseCommandStates()
        {
            RefreshCommand.RaiseCanExecuteChanged();
            AddCommand.RaiseCanExecuteChanged();
            SaveCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
            MoveUpCommand.RaiseCanExecuteChanged();
            MoveDownCommand.RaiseCanExecuteChanged();
        }

        private void RaiseEmptyStates()
        {
            RaisePropertyChanged("IsEmpty");
            RaisePropertyChanged("EmptyText");
        }

        private void Notify(string message)
        {
            var handler = ToastRequested;
            if (handler != null && !string.IsNullOrEmpty(message)) handler(message);
        }
    }
}
