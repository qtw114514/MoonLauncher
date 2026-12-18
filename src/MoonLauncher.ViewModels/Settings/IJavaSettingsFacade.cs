using System.Collections.Generic;
using System.Threading.Tasks;

namespace MoonLauncher.ViewModels.Settings
{
    public interface IJavaSettingsFacade
    {
        Task<IList<JavaRuntimeOption>> ScanJavaAsync();

        Task<JavaRuntimeOption> DownloadJavaAsync();

        Task<JavaRuntimeOption> DownloadJavaAsync(string vendor, int major);
    }

    public sealed class JavaRuntimeOption
    {
        public JavaRuntimeOption(string name, string path)
        {
            Name = name ?? string.Empty;
            Path = path ?? string.Empty;
        }

        public string Name { get; private set; }

        public string Path { get; private set; }
    }
}
