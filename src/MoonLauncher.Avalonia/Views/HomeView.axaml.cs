using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace MoonLauncher.Avalonia.Views
{
    public partial class HomeView : UserControl
    {
        private const double AutoScrollBottomThreshold = 24.0;

        private INotifyPropertyChanged _observedViewModel;

        public HomeView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void OnDataContextChanged(object sender, EventArgs e)
        {
            if (_observedViewModel != null)
            {
                _observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }

            _observedViewModel = DataContext as INotifyPropertyChanged;
            if (_observedViewModel != null)
            {
                _observedViewModel.PropertyChanged += OnViewModelPropertyChanged;
            }
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "GameLog" || GameLogBox == null)
            {
                return;
            }

            if (GameLogBox.SelectionStart != GameLogBox.SelectionEnd)
            {
                return;
            }

            ScrollViewer scrollViewer = GameLogBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (scrollViewer == null)
            {
                return;
            }

            bool nearBottom = scrollViewer.Extent.Height <= scrollViewer.Viewport.Height
                || scrollViewer.Offset.Y + scrollViewer.Viewport.Height >= scrollViewer.Extent.Height - AutoScrollBottomThreshold;
            if (!nearBottom)
            {
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (GameLogBox == null || GameLogBox.SelectionStart != GameLogBox.SelectionEnd)
                {
                    return;
                }

                scrollViewer.Offset = new Vector(scrollViewer.Offset.X, scrollViewer.Extent.Height);
            }, DispatcherPriority.Background);
        }
    }
}
