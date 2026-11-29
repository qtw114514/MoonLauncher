using System;
using System.Threading.Tasks;
using Avalonia;

namespace MoonLauncher.Avalonia
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            RegisterGlobalExceptionHandlers();
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        private static void RegisterGlobalExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
                App.HandleUnhandledException("AppDomain", args.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (sender, args) =>
            {
                args.SetObserved();
                App.HandleUnhandledException("TaskScheduler", args.Exception);
            };
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
        }
    }
}
