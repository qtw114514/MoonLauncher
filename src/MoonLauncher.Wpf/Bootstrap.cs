using System;
using System.IO;
using System.Reflection;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Wpf
{
    internal static class Bootstrap
    {
        [STAThread]
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedDependency;
            return RunApplication(args);
        }

        private static int RunApplication(string[] args)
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

            var app = new App();
            return app.Run();
        }

        private static Assembly ResolveEmbeddedDependency(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            Stream stream = typeof(Bootstrap).Assembly.GetManifestResourceStream("MoonLauncher.Wpf." + name + ".dll");
            if (stream == null)
            {
                return null;
            }

            using (stream)
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return Assembly.Load(buffer.ToArray());
            }
        }
    }
}
