using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Settings;

namespace MoonLauncher.Avalonia.Views
{
    public partial class SettingsView : UserControl
    {
        private readonly PillMover _pillMover = new PillMover();
        private SettingsViewModel _viewModel;

        public SettingsView()
        {
            AvaloniaXamlLoader.Load(this);
            DataContextChanged += OnDataContextChanged;
            LayoutUpdated += OnLayoutUpdated;
        }

        // 纯视觉：模式与分类导航的滑动胶囊跟随选中项
        private void OnDataContextChanged(object sender, EventArgs args)
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }

            _viewModel = DataContext as SettingsViewModel;
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            }

            Dispatcher.UIThread.Post(() => UpdatePills(false), DispatcherPriority.Loaded);
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "SelectedMode" || args.PropertyName == "IsCommonMode"
                || args.PropertyName == "IsAdvancedMode")
            {
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateModePill(true);
                    UpdateNavPill(false);
                }, DispatcherPriority.Loaded);
            }
            else if (args.PropertyName == "SelectedSection")
            {
                Dispatcher.UIThread.Post(() => UpdateNavPill(true), DispatcherPriority.Loaded);
            }
        }

        private void OnLayoutUpdated(object sender, EventArgs args)
        {
            if (_pillMover.IsAnimating)
            {
                return;
            }

            UpdatePills(false);
        }

        private void UpdatePills(bool animate)
        {
            UpdateModePill(animate);
            UpdateNavPill(animate);
        }

        private void UpdateModePill(bool animate)
        {
            Border pill = this.FindControl<Border>("ModePill");
            Button target = this.FindControl<Button>(_viewModel != null && _viewModel.IsCommonMode
                ? "CommonModeButton"
                : "AdvancedModeButton");
            if (pill == null || target == null || _viewModel == null)
            {
                return;
            }

            _pillMover.Move(pill, pill.Parent as Canvas, target, animate);
        }

        private void UpdateNavPill(bool animate)
        {
            if (_viewModel == null)
            {
                return;
            }

            Border commonPill = this.FindControl<Border>("CommonNavPill");
            Border advancedPill = this.FindControl<Border>("AdvancedNavPill");
            StackPanel commonStack = this.FindControl<StackPanel>("CommonNavStack");
            StackPanel advancedStack = this.FindControl<StackPanel>("AdvancedNavStack");
            if (commonPill == null || advancedPill == null)
            {
                return;
            }

            if (_viewModel.IsCommonMode)
            {
                advancedPill.Opacity = 0;
                Button target = FindNavButton(commonStack, _viewModel.SelectedSection);
                _pillMover.Move(commonPill, commonPill.Parent as Canvas, target, animate);
            }
            else
            {
                commonPill.Opacity = 0;
                Button target = FindNavButton(advancedStack, _viewModel.SelectedSection);
                _pillMover.Move(advancedPill, advancedPill.Parent as Canvas, target, animate);
            }
        }

        private static Button FindNavButton(StackPanel stack, string section)
        {
            if (stack == null)
            {
                return null;
            }

            for (int i = 0; i < stack.Children.Count; i++)
            {
                Button button = stack.Children[i] as Button;
                if (button != null && string.Equals(button.Tag as string, section, StringComparison.Ordinal))
                {
                    return button;
                }
            }

            return null;
        }
    }
}
