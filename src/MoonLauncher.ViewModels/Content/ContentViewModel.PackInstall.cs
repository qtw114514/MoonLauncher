using System;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Content
{
    public sealed partial class ContentViewModel
    {
        private readonly Func<string, ModpackInfo> _localPackInfoReader;
        private string _installModpackName;
        private string _importInstanceName;
        private bool _importNameEdited;
        private string _importDetectedVersionText = string.Empty;
        private string _importNameConflictText = string.Empty;
        private bool _hasImportNameConflict;
        private string _installNameConflictText = string.Empty;
        private bool _hasInstallNameConflict;

        public string InstallModpackName
        {
            get { return _installModpackName; }
            set
            {
                if (string.Equals(_installModpackName, value, StringComparison.Ordinal))
                {
                    return;
                }
                _installModpackName = value ?? string.Empty;
                HasInstallNameConflict = false;
                InstallNameConflictText = string.Empty;
                RaisePropertyChanged("InstallModpackName");
            }
        }

        public string ImportInstanceName
        {
            get { return _importInstanceName; }
            set
            {
                if (string.Equals(_importInstanceName, value, StringComparison.Ordinal))
                {
                    return;
                }
                _importInstanceName = value ?? string.Empty;
                _importNameEdited = true;
                HasImportNameConflict = false;
                ImportNameConflictText = string.Empty;
                RaisePropertyChanged("ImportInstanceName");
            }
        }

        public string PackMcVersionDisplayText
        {
            get
            {
                ProjectFileEntry file = SelectedFile;
                if (file != null && file.GameVersions.Count > 0)
                {
                    return L.ContentUi.PackVersionLabel + "：" + string.Join(", ", file.GameVersions.ToArray());
                }
                if (SelectedResult != null && SelectedResult.GameVersions != null && SelectedResult.GameVersions.Count > 0)
                {
                    return L.ContentUi.PackVersionLabel + "：" + string.Join(", ", SelectedResult.GameVersions.ToArray());
                }
                return string.Empty;
            }
        }

        public bool HasPackMcVersionDisplayText { get { return !string.IsNullOrEmpty(PackMcVersionDisplayText); } }

        public string PackVersionLabelText { get { return L.ContentUi.PackVersionLabel; } }

        public string PackInstanceNameLabel { get { return L.ContentUi.PackInstanceNameLabel; } }

        public string PackInstanceNameHint { get { return L.ContentUi.PackInstanceNameHint; } }

        public string ImportDetectedVersionText
        {
            get { return _importDetectedVersionText; }
            private set
            {
                if (string.Equals(_importDetectedVersionText, value, StringComparison.Ordinal)) return;
                _importDetectedVersionText = value ?? string.Empty;
                RaisePropertyChanged("ImportDetectedVersionText");
                RaisePropertyChanged("HasImportDetectedVersion");
            }
        }

        public bool HasImportDetectedVersion { get { return !string.IsNullOrEmpty(_importDetectedVersionText); } }

        public string ImportNameConflictText
        {
            get { return _importNameConflictText; }
            private set
            {
                if (string.Equals(_importNameConflictText, value, StringComparison.Ordinal)) return;
                _importNameConflictText = value ?? string.Empty;
                RaisePropertyChanged("ImportNameConflictText");
            }
        }

        public bool HasImportNameConflict
        {
            get { return _hasImportNameConflict; }
            private set
            {
                if (_hasImportNameConflict == value) return;
                _hasImportNameConflict = value;
                RaisePropertyChanged("HasImportNameConflict");
            }
        }

        public string InstallNameConflictText
        {
            get { return _installNameConflictText; }
            private set
            {
                if (string.Equals(_installNameConflictText, value, StringComparison.Ordinal)) return;
                _installNameConflictText = value ?? string.Empty;
                RaisePropertyChanged("InstallNameConflictText");
            }
        }

        public bool HasInstallNameConflict
        {
            get { return _hasInstallNameConflict; }
            private set
            {
                if (_hasInstallNameConflict == value) return;
                _hasInstallNameConflict = value;
                RaisePropertyChanged("HasInstallNameConflict");
            }
        }

        private void PackMcRefreshLabels()
        {
            RaisePropertyChanged("PackVersionLabelText");
            RaisePropertyChanged("PackInstanceNameLabel");
            RaisePropertyChanged("PackInstanceNameHint");
        }

        private void SetImportNameDefault(string name)
        {
            _importInstanceName = name ?? string.Empty;
            _importNameEdited = false;
            RaisePropertyChanged("ImportInstanceName");
        }

        private void ResetInstallModpackNameForFile(ProjectFileEntry file)
        {
            string name = file == null ? string.Empty : (!string.IsNullOrWhiteSpace(file.DisplayName) ? file.DisplayName : file.FileName);
            _installModpackName = name ?? string.Empty;
            HasInstallNameConflict = false;
            InstallNameConflictText = string.Empty;
            RaisePropertyChanged("InstallModpackName");
        }

        private void ShowModpackNameConflict(string requestedName, string message)
        {
            string text = string.IsNullOrEmpty(message) ? L.Content.Pack.NameConflict : message;
            HasInstallNameConflict = true;
            InstallNameConflictText = text;
            if (WarningToastRequested != null)
            {
                WarningToastRequested(string.IsNullOrWhiteSpace(requestedName) ? text : string.Format(L.Content.Pack.NameConflict, requestedName));
            }
        }

        private void ShowImportNameConflict(string packPath, string message)
        {
            ImportNameConflictText = message ?? L.Content.Pack.NameConflict;
            HasImportNameConflict = true;
            if (packPath != null && !string.Equals(ImportPackPath, packPath, StringComparison.Ordinal))
            {
                _importPackPath = packPath;
                RaisePropertyChanged("ImportPackPath");
            }
            IsImportDialogOpen = true;
            if (WarningToastRequested != null)
            {
                WarningToastRequested(ImportNameConflictText);
            }
        }

        private void PreviewLocalPackForName(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || _localPackInfoReader == null)
            {
                ImportDetectedVersionText = string.Empty;
                if (!string.IsNullOrWhiteSpace(path)) SetImportNameDefault(System.IO.Path.GetFileNameWithoutExtension(path));
                return;
            }
            SetImportNameDefault(System.IO.Path.GetFileNameWithoutExtension(path));
            string capturedPath = path;
            var ignored = Task.Run(async delegate
            {
                ModpackInfo info = null;
                try
                {
                    info = await Task.Run(() => _localPackInfoReader(capturedPath)).ConfigureAwait(false);
                }
                catch
                {
                }
                RunOnUi(delegate
                {
                    if (!string.Equals(ImportPackPath, capturedPath, StringComparison.Ordinal)) return;
                    if (info != null)
                    {
                        if (!_importNameEdited && !string.IsNullOrWhiteSpace(info.Name))
                        {
                            SetImportNameDefault(info.Name);
                        }
                        ImportDetectedVersionText = string.IsNullOrWhiteSpace(info.McVersion)
                            ? string.Empty
                            : L.ContentUi.PackVersionLabel + "：" + info.McVersion;
                    }
                    else
                    {
                        ImportDetectedVersionText = string.Empty;
                    }
                });
            });
        }
    }
}
