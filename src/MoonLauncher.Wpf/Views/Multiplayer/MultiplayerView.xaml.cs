using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MoonLauncher.ViewModels.Multiplayer;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Views.Multiplayer
{
    public partial class MultiplayerView : UserControl
    {
        private const double NetworkRowStep = 34;
        private static readonly Duration NetworkPillDuration = new Duration(TimeSpan.FromSeconds(0.3));
        private MultiplayerViewModel _viewModel;

        public MultiplayerView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            DataContextChanged += OnDataContextChanged;
        }

        private void OnLoaded(object sender, RoutedEventArgs args)
        {
            AttachViewModel();
            UpdateNetworkPill(false);
        }

        private void OnUnloaded(object sender, RoutedEventArgs args)
        {
            DetachViewModel();
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            AttachViewModel();
            UpdateNetworkPill(false);
        }

        private void AttachViewModel()
        {
            var viewModel = DataContext as MultiplayerViewModel;
            if (ReferenceEquals(_viewModel, viewModel))
            {
                return;
            }

            DetachViewModel();
            _viewModel = viewModel;
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            }
        }

        private void DetachViewModel()
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                _viewModel = null;
            }
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == nameof(MultiplayerViewModel.SelectedSection))
            {
                UpdateNetworkPill(IsLoaded);
            }
        }

        private void UpdateNetworkPill(bool animate)
        {
            if (_viewModel == null || NetworkPill == null)
            {
                return;
            }

            double offset = 0;
            if (_viewModel.SelectedSection == MultiplayerSection.Lan)
            {
                offset = NetworkRowStep;
            }
            else if (_viewModel.SelectedSection == MultiplayerSection.Server)
            {
                offset = NetworkRowStep * 2;
            }

            var transform = NetworkPill.RenderTransform as TranslateTransform;
            if (transform == null)
            {
                transform = new TranslateTransform();
                NetworkPill.RenderTransform = transform;
            }

            transform.BeginAnimation(TranslateTransform.YProperty, null);
            double current = transform.Y;
            if (!animate || IsMotionReduced() || Math.Abs(current - offset) < 0.01)
            {
                transform.Y = offset;
                return;
            }

            var animation = new DoubleAnimation(current, offset, NetworkPillDuration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            transform.BeginAnimation(TranslateTransform.YProperty, animation);
        }

        private bool IsMotionReduced()
        {
            var window = Window.GetWindow(this);
            var viewModel = window == null ? null : window.DataContext as MainViewModel;
            return viewModel != null && viewModel.Settings != null && viewModel.Settings.IsMotionReduced;
        }
    }
}
