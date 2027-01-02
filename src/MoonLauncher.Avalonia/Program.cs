using System;
using System.Threading.Tasks;
using Avalonia;
using MoonLauncher.Core.Updates;
using MoonLauncher.Tui;

namespace MoonLauncher.Avalonia
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            int exitCode;
            if (MoonLauncher.Plugins.L1.Wasm.WasmPluginHostCli.TryRun(args, out exitCode))
            {
                return exitCode;
            }

            if (SelfUpdateApplier.TryRun(args, out exitCode))
            {
                return exitCode;
            }

            if (MoonLauncher.Tui.Cli.WidgetCli.TryRun(args, out exitCode))
            {
                return exitCode;
            }

            if (HasTuiArgument(args))
            {
                RegisterTuiExceptionHandlers();
                return TuiApp.Run("avalonia");
            }

            RegisterGlobalExceptionHandlers();
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }

        private static bool HasTuiArgument(string[] args)
        {
            if (args == null)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--tui", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RegisterTuiExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
                TuiApp.HandleUnhandledException("AppDomain", args.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (sender, args) =>
            {
                args.SetObserved();
                TuiApp.HandleUnhandledException("TaskScheduler", args.Exception);
            };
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
