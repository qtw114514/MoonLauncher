using System;
using System.Collections.Generic;
using System.IO;

namespace MoonLauncher.Core.Platform
{
    public static class JavaInstallLocator
    {
        internal static Func<IList<string>> HomeDirectoriesOverride { get; set; }

        public static IList<string> EnumerateCandidateHomes()
        {
            if (HomeDirectoriesOverride != null)
            {
                return HomeDirectoriesOverride();
            }

            var homes = new List<string>();
            string javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrWhiteSpace(javaHome))
            {
                AddHome(homes, javaHome.Trim().Trim('"'));
            }

            if (PlatformInfo.IsWindows)
            {
                string[] vendors = { "Java", "Eclipse Adoptium", "Eclipse Foundation", "Amazon Corretto", "Microsoft", "Zulu", "BellSoft", "Semeru", "OpenJDK" };
                string programFiles = Environment.GetEnvironmentVariable("ProgramFiles");
                AddVendorHomes(homes, programFiles, vendors);
                if (PlatformInfo.Is64Bit)
                {
                    string programFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
                    if (!string.Equals(programFiles, programFilesX86, PlatformInfo.PathComparison))
                    {
                        AddVendorHomes(homes, programFilesX86, vendors);
                    }
                }
            }
            else if (PlatformInfo.IsMac)
            {
                AddChildren(homes, "/Library/Java/JavaVirtualMachines", "Contents/Home");
            }
            else if (PlatformInfo.IsLinux)
            {
                AddChildren(homes, "/usr/lib/jvm", null);
            }

            return homes;
        }

        private static void AddVendorHomes(List<string> homes, string root, string[] vendors)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return;
            }

            for (int i = 0; i < vendors.Length; i++)
            {
                string vendorDir = Path.Combine(root, vendors[i]);
                AddChildren(homes, vendorDir, null);
            }
        }

        private static void AddChildren(List<string> homes, string parent, string homeSuffix)
        {
            string[] children;
            try
            {
                if (!Directory.Exists(parent))
                {
                    return;
                }

                children = Directory.GetDirectories(parent);
            }
            catch (Exception)
            {
                return;
            }

            for (int i = 0; i < children.Length; i++)
            {
                AddHome(homes, homeSuffix == null ? children[i] : Path.Combine(children[i], homeSuffix));
            }
        }

        private static void AddHome(List<string> homes, string home)
        {
            try
            {
                string full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(home));
                if (Directory.Exists(Path.Combine(full, "bin")) && !homes.Contains(full))
                {
                    homes.Add(full);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
