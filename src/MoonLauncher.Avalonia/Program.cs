using System;
using System.Threading.Tasks;
using Avalonia;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Avalonia
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            int exitCode;
            if (SelfUpdateApplier.TryRun(args, out exitCode))
            {
                return exitCode;
            }

            RegisterGlobalExceptionHandlers();
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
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
