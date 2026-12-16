using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.Tasks;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views.Overlays
{
    internal sealed class CommandPaletteDialog : Dialog
    {
        private readonly MainViewModel _viewModel;
        private readonly TextField _searchInput;
        private readonly ListView _resultsList;
        private readonly Label _emptyLabel;
        private readonly List<GlobalSearchEntry> _displayed = new List<GlobalSearchEntry>();
        private bool _updating;

        public CommandPaletteDialog(MainViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.SearchTriggerLabel + " (" + viewModel.SearchShortcutLabel + ")";
            Width = Dim.Percent(68);
            Height = Dim.Percent(62);
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            _searchInput = TuiComponents.CreateInput(viewModel.SearchPlaceholder);
            _searchInput.X = 1;
            _searchInput.Y = 1;
            _searchInput.Width = Dim.Fill(1);
            _searchInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.GlobalSearchText = _searchInput.Text ?? string.Empty;
                }
            };
            _searchInput.Accepting += (sender, args) =>
            {
                args.Cancel = true;
                ExecuteSelected();
            };

            _resultsList = TuiComponents.CreateListView();
            _resultsList.X = 1;
            _resultsList.Y = 3;
            _resultsList.Width = Dim.Fill(1);
            _resultsList.Height = Dim.Fill(2);
            _resultsList.SelectedItemChanged += (sender, args) =>
            {
                if (!_updating && args.Item >= 0 && args.Item < _displayed.Count)
                {
                    _viewModel.SelectedSearchResult = _displayed[args.Item];
                }
            };
            _resultsList.OpenSelectedItem += (sender, args) => ExecuteSelected();

            _emptyLabel = new Label
            {
                X = Pos.Center(),
                Y = Pos.Center(),
                Text = viewModel.SearchEmptyText,
                ColorScheme = TuiTheme.Muted,
            };

            Add(_searchInput, _resultsList, _emptyLabel);

            Button closeBtn = TuiComponents.CreateSecondaryButton(L.Ui.CommonClose, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseSearchCommand);
                Application.RequestStop(this);
            });
            Button goBtn = TuiComponents.CreatePrimaryButton(L.Ui.CommonOk, ExecuteSelected);
            AddButton(closeBtn);
            AddButton(goBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void ExecuteSelected()
        {
            int idx = _resultsList.SelectedItem;
            if (idx >= 0 && idx < _displayed.Count)
            {
                _viewModel.SelectedSearchResult = _displayed[idx];
            }

            TuiComponents.ExecuteCommand(_viewModel.ConfirmSearchCommand);
            Application.RequestStop(this);
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsSearchOpen" && !_viewModel.IsSearchOpen)
            {
                Application.RequestStop(this);
                return;
            }

            Refresh();
        }

        private void Refresh()
        {
            if (_updating)
            {
                return;
            }

            _updating = true;
            try
            {
                TuiComponents.SetFieldText(_searchInput, _viewModel.GlobalSearchText);
                _displayed.Clear();
                var rows = new List<string>();
                int selectedIdx = 0;
                IList<GlobalSearchEntry> results = _viewModel.SearchResults;
                if (results != null)
                {
                    for (int i = 0; i < results.Count; i++)
                    {
                        GlobalSearchEntry entry = results[i];
                        _displayed.Add(entry);
                        string cat = entry.HasCategory ? "[" + entry.Category + "] " : string.Empty;
                        rows.Add(cat + entry.Name + TuiComponents.SeparatorDot + entry.Hint);
                        if (ReferenceEquals(entry, _viewModel.SelectedSearchResult))
                        {
                            selectedIdx = i;
                        }
                    }
                }

                bool hasResults = rows.Count > 0;
                _resultsList.Visible = hasResults;
                _emptyLabel.Visible = !hasResults;
                TuiComponents.SetListItems(_resultsList, rows, selectedIdx);
            }
            finally
            {
                _updating = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _viewModel.PropertyChanged -= OnViewModelChanged;
            }

            base.Dispose(disposing);
        }
    }

    internal sealed class TasksDrawerDialog : Dialog
    {
        private readonly MainViewModel _mainViewModel;
        private readonly TasksViewModel _tasks;
        private readonly ListView _tasksList;
        private readonly Label _emptyLabel;
        private readonly Label _detailLabel;
        private readonly Button _pauseButton;
        private readonly Button _resumeButton;
        private readonly Button _cancelButton;
        private readonly Button _retryButton;
        private readonly Button _clearButton;
        private readonly List<TaskRowViewModel> _displayed = new List<TaskRowViewModel>();

        public TasksDrawerDialog(MainViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            _tasks = mainViewModel.Tasks;

            Title = mainViewModel.TasksTitle;
            Width = Dim.Percent(78);
            Height = Dim.Percent(70);
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            _tasksList = TuiComponents.CreateListView();
            _tasksList.X = 1;
            _tasksList.Y = 1;
            _tasksList.Width = Dim.Fill(1);
            _tasksList.Height = Dim.Fill(6);
            _tasksList.SelectedItemChanged += (sender, args) => RefreshSelectedControls();

            _emptyLabel = new Label
            {
                X = Pos.Center(),
                Y = Pos.Center(),
                ColorScheme = TuiTheme.Muted,
            };

            _detailLabel = new Label
            {
                X = 1,
                Y = Pos.AnchorEnd(5),
                Width = Dim.Fill(1),
                Height = 2,
                ColorScheme = TuiTheme.SubtleCard,
            };

            _pauseButton = TuiComponents.CreateSecondaryButton(L.Tasks.Pause, () => RunOnSelected(r => r.PauseCommand));
            _pauseButton.X = 1;
            _pauseButton.Y = Pos.AnchorEnd(3);

            _resumeButton = TuiComponents.CreateSecondaryButton(L.Tasks.Resume, () => RunOnSelected(r => r.ResumeCommand));
            _resumeButton.X = Pos.Right(_pauseButton) + 1;
            _resumeButton.Y = Pos.AnchorEnd(3);

            _cancelButton = TuiComponents.CreateDangerButton(L.Tasks.Cancel, () => RunOnSelected(r => r.CancelCommand));
            _cancelButton.X = Pos.Right(_resumeButton) + 1;
            _cancelButton.Y = Pos.AnchorEnd(3);

            _retryButton = TuiComponents.CreatePrimaryButton(L.Tasks.Retry, () => RunOnSelected(r => r.RetryCommand));
            _retryButton.X = Pos.Right(_cancelButton) + 1;
            _retryButton.Y = Pos.AnchorEnd(3);

            Add(_tasksList, _emptyLabel, _detailLabel, _pauseButton, _resumeButton, _cancelButton, _retryButton);

            _clearButton = TuiComponents.CreateSecondaryButton(_tasks.ClearEndedText, () =>
                TuiComponents.ExecuteCommand(_tasks.ClearEndedCommand));
            Button closeBtn = TuiComponents.CreatePrimaryButton(L.Ui.CommonClose, () =>
            {
                TuiComponents.ExecuteCommand(_mainViewModel.CloseTasksCommand);
                Application.RequestStop(this);
            });
            AddButton(_clearButton);
            AddButton(closeBtn);

            _mainViewModel.PropertyChanged += OnMainChanged;
            _tasks.PropertyChanged += OnTasksChanged;
            _tasks.Tasks.CollectionChanged += OnCollectionChanged;
            Refresh();
        }

        private void RunOnSelected(Func<TaskRowViewModel, System.Windows.Input.ICommand> selector)
        {
            int idx = _tasksList.SelectedItem;
            if (idx >= 0 && idx < _displayed.Count)
            {
                TuiComponents.ExecuteCommand(selector(_displayed[idx]));
                Refresh();
            }
        }

        private void OnMainChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsTaskDrawerOpen" && !_mainViewModel.IsTaskDrawerOpen)
            {
                Application.RequestStop(this);
            }
        }

        private void OnTasksChanged(object sender, PropertyChangedEventArgs args)
        {
            Refresh();
        }

        private void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            Refresh();
        }

        private void Refresh()
        {
            _displayed.Clear();
            var rows = new List<string>();
            for (int i = 0; i < _tasks.Tasks.Count; i++)
            {
                TaskRowViewModel row = _tasks.Tasks[i];
                _displayed.Add(row);
                string bar = TuiComponents.RenderProgressBar(row.Progress, 14);
                string speed = row.HasSpeed ? " " + row.SpeedText : string.Empty;
                rows.Add(row.Title + "  " + bar + " " + row.ProgressText + " [" + row.StatusText + "]" + speed);
            }

            bool hasRows = rows.Count > 0;
            _tasksList.Visible = hasRows;
            _emptyLabel.Visible = !hasRows;
            _emptyLabel.Text = _tasks.EmptyDrawerTitle + TuiComponents.SeparatorDot + _tasks.EmptyDrawerDesc;
            _clearButton.Enabled = _tasks.ClearEndedCommand.CanExecute(null);
            TuiComponents.SetListItems(_tasksList, rows, _tasksList.SelectedItem);
            RefreshSelectedControls();
        }

        private void RefreshSelectedControls()
        {
            int idx = _tasksList.SelectedItem;
            if (idx >= 0 && idx < _displayed.Count)
            {
                TaskRowViewModel row = _displayed[idx];
                string extra = row.HasBytes ? row.BytesText : string.Empty;
                if (row.HasSource)
                {
                    extra = string.IsNullOrEmpty(extra) ? row.SourceText : extra + TuiComponents.SeparatorDot + row.SourceText;
                }

                if (row.HasError)
                {
                    extra = string.IsNullOrEmpty(extra) ? row.Error : extra + TuiComponents.SeparatorDot + row.Error;
                }

                _detailLabel.Text = (row.Detail ?? string.Empty) + (string.IsNullOrEmpty(extra) ? string.Empty : "\n" + extra);
                _pauseButton.Enabled = row.CanPause;
                _resumeButton.Enabled = row.CanResume;
                _cancelButton.Enabled = row.CanCancel;
                _retryButton.Enabled = row.CanRetry;
            }
            else
            {
                _detailLabel.Text = string.Empty;
                _pauseButton.Enabled = false;
                _resumeButton.Enabled = false;
                _cancelButton.Enabled = false;
                _retryButton.Enabled = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _mainViewModel.PropertyChanged -= OnMainChanged;
                _tasks.PropertyChanged -= OnTasksChanged;
                _tasks.Tasks.CollectionChanged -= OnCollectionChanged;
            }

            base.Dispose(disposing);
        }
    }
}
