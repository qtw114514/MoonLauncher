using System;
using System.IO;
using System.Reflection;

namespace MoonLauncher.Wpf
{
    internal static class Bootstrap
    {
        [STAThread]
        public static void Main()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedDependency;
            RunApplication();
        }

        // 单独成方法：JIT 在方法入口解析类型引用，注册必须早于 App 类型的首次解析
        private static void RunApplication()
        {
            var app = new App();
            app.Run();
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
