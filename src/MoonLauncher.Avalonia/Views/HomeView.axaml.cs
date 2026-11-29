using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

namespace MoonLauncher.Avalonia.Views
{
    public partial class HomeView : UserControl
    {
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

        // 纯视觉滚动，无业务判断；VM 不得引用 UI 类型，滚动只能在这一层做
        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "GameLog")
            {
                return;
            }

            if (GameLogBox == null)
            {
                return;
            }

            ScrollViewer scrollViewer = GameLogBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (scrollViewer != null)
            {
                scrollViewer.Offset = new Vector(scrollViewer.Offset.X, scrollViewer.Extent.Height);
            }
        }
    }
}
