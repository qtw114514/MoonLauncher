using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Ui
{
    public interface IShellService
    {
        void OpenUrl(string url);

        void OpenFolder(string path);

        // 协议注册随安装器落地；未完成前一律返回 false
        Task<bool> RegisterProtocolAsync(string scheme);

        // 回收站不可用（非 Windows 或文件不存在）时返回 false，调用方走永久删除
        bool TryMoveToRecycle(string path);
    }
}
