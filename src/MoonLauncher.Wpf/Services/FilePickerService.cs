using System.Threading.Tasks;
using System.Windows.Forms;
using MoonLauncher.Abstractions.Ui;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace MoonLauncher.Wpf.Services
{
    public sealed class FilePickerService : IFilePickerService
    {
        // net48 没有 WPF 原生的文件夹选择器；FolderBrowserDialog 是框架自带，winforms 互操作零额外依赖
        public Task<string> PickFileAsync(string filters)
        {
            var dialog = new OpenFileDialog { Filter = filters };
            return Task.FromResult(dialog.ShowDialog() == true ? dialog.FileName : null);
        }

        public Task<string> PickFolderAsync()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                return Task.FromResult(dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null);
            }
        }

        public Task<string> SaveFileAsync(string defaultName)
        {
            var dialog = new SaveFileDialog { FileName = defaultName, OverwritePrompt = true };
            return Task.FromResult(dialog.ShowDialog() == true ? dialog.FileName : null);
        }
    }
}
