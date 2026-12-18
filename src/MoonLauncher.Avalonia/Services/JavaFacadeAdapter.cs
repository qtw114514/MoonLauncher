using System.Collections.Generic;
using System.Threading.Tasks;
using CoreJava = MoonLauncher.Core.Game.IJavaSettingsFacade;
using CoreOption = MoonLauncher.Core.Game.JavaRuntimeOption;
using VmJava = MoonLauncher.ViewModels.Settings.IJavaSettingsFacade;
using VmOption = MoonLauncher.ViewModels.Settings.JavaRuntimeOption;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class JavaFacadeAdapter : VmJava
    {
        private readonly CoreJava _inner;

        public JavaFacadeAdapter(CoreJava inner)
        {
            _inner = inner;
        }

        public async Task<IList<VmOption>> ScanJavaAsync()
        {
            IList<CoreOption> result = await _inner.ScanJavaAsync().ConfigureAwait(false);
            var options = new List<VmOption>(result.Count);
            for (int i = 0; i < result.Count; i++)
            {
                options.Add(new VmOption(result[i].Name, result[i].Path));
            }

            return options;
        }

        public async Task<VmOption> DownloadJavaAsync()
        {
            CoreOption option = await _inner.DownloadJavaAsync().ConfigureAwait(false);
            return new VmOption(option.Name, option.Path);
        }

        public async Task<VmOption> DownloadJavaAsync(string vendor, int major)
        {
            CoreOption option = await _inner.DownloadJavaAsync(vendor, major).ConfigureAwait(false);
            return new VmOption(option.Name, option.Path);
        }
    }
}
