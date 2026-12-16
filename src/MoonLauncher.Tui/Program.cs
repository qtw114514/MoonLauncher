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
            if (SelfUpdateApplier.TryRun(args, out exitCode))
            {
                return exitCode;
            }

            RegisterGlobalExceptionHandlers();
            return App.Run();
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
    }
}
