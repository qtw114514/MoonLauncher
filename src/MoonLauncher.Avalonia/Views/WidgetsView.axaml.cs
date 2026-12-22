using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using MoonLauncher.ViewModels.Ui.Widgets;

namespace MoonLauncher.Avalonia.Views
{
    public partial class WidgetsView : UserControl
    {
        public WidgetsView()
        {
            AvaloniaXamlLoader.Load(this);
            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, OnDragOver);
            AddHandler(DragDrop.DropEvent, OnDrop);
        }

        private void OnDragOver(object sender, DragEventArgs args)
        {
            args.DragEffects = args.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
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

            var files = args.Data.GetFiles();
            if (files == null)
            {
                return;
            }
            var paths = new System.Collections.Generic.List<string>();
            foreach (var file in files)
            {
                paths.Add(file.Path.LocalPath);
            }
            string preferred = WidgetsViewModel.SelectPreferredInstallFile(paths);
            if (preferred != null)
            {
                viewModel.InstallFileCommand.Execute(preferred);
            }
        }
    }
}
