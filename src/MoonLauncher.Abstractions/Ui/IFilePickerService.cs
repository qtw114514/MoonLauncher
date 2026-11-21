using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Ui
{
    public interface IFilePickerService
    {
        // filters 形如 "版本描述文件|*.json";用户取消时返回 null
        Task<string> PickFileAsync(string filters);

        Task<string> PickFolderAsync();

        Task<string> SaveFileAsync(string defaultName);
    }
}
