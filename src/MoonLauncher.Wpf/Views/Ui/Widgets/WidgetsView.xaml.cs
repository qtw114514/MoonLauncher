using System.Windows;
using System.Windows.Controls;
using MoonLauncher.ViewModels.Ui.Widgets;

namespace MoonLauncher.Wpf.Views.Ui.Widgets
{
    public partial class WidgetsView : UserControl
    {
        public WidgetsView()
        {
            InitializeComponent();
        }

        private void OnDragOver(object sender, DragEventArgs args)
        {
            args.Effects = args.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            args.Handled = true;
        }

        private void OnDrop(object sender, DragEventArgs args)
        {
            args.Handled = true;
            var viewModel = DataContext as WidgetsViewModel;
            if (viewModel == null)
            {
                return;
            }

            string[] files = args.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0)
            {
                return;
            }

            string preferred = WidgetsViewModel.SelectPreferredInstallFile(files);
            if (preferred != null)
            {
                viewModel.InstallFileCommand.Execute(preferred);
            }
        }
    }
}
