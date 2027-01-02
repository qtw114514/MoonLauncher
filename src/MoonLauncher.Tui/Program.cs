using System;
using System.Threading.Tasks;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Tui
{
    internal static class Program
    {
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

            if (Cli.WidgetCli.TryRun(args, out exitCode))
            {
                return exitCode;
            }

            RegisterGlobalExceptionHandlers();
            return TuiApp.Run();
        }

        private static void RegisterGlobalExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
                TuiApp.HandleUnhandledException("AppDomain", args.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (sender, args) =>
            {
                args.SetObserved();
                TuiApp.HandleUnhandledException("TaskScheduler", args.Exception);
            };
        }
    }
}
