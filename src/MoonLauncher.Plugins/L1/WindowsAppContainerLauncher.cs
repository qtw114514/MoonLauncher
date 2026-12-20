using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Plugins.L1
{
    internal sealed class AppContainerProcess : IDisposable
    {
        public Process Process { get; set; }
        public IntPtr ProcessHandle { get; set; }
        public Stream StandardInput { get; set; }
        public Stream StandardOutput { get; set; }
        public Stream StandardError { get; set; }

        public void Dispose()
        {
            StandardInput?.Dispose();
            StandardOutput?.Dispose();
            StandardError?.Dispose();
            Process?.Dispose();
            if (ProcessHandle != IntPtr.Zero)
            {
                WindowsAppContainerLauncher.CloseHandle(ProcessHandle);
                ProcessHandle = IntPtr.Zero;
            }
        }
    }

    internal static class WindowsAppContainerLauncher
    {
        public static AppContainerProcess Start(string pluginId, string version, string hostPath, string assemblyPath, string privateDirectory, bool enableNetwork)
        {
            string exe = ResolveExecutable(hostPath, out string arguments);
            string acName = ProfileName(pluginId, version);
            int hr = CreateAppContainerProfile(acName, acName, "MoonLauncher isolated L1 widget host", IntPtr.Zero, 0, out IntPtr sid);
            if (hr == unchecked((int)0x800700B7) || sid == IntPtr.Zero)
            {
                DeleteAppContainerProfile(acName);
                hr = CreateAppContainerProfile(acName, acName, "MoonLauncher isolated L1 widget host", IntPtr.Zero, 0, out sid);
            }

            if (hr != 0 || sid == IntPtr.Zero)
            {
                throw new PluginTrustException("failed to create L1 AppContainer profile (0x" + hr.ToString("X8") + ")");
            }

            try
            {
                string sidText = SidToString(sid);
                GrantDirectoryAccess(sid, Path.GetDirectoryName(assemblyPath), false);
                string hostDirectory = Path.GetDirectoryName(exe);
                if (!string.IsNullOrEmpty(hostDirectory))
                {
                    GrantDirectoryAccess(sid, hostDirectory, false);
                }

                Directory.CreateDirectory(privateDirectory);
                GrantDirectoryAccess(sid, privateDirectory, true);
                return LaunchInContainer(sid, enableNetwork, exe, arguments, privateDirectory);
            }
            catch
            {
                if (sid != IntPtr.Zero)
                {
                    FreeSid(sid);
                }

                throw;
            }
        }

        public static void DeleteProfile(string pluginId, string version)
        {
            DeleteAppContainerProfile(ProfileName(pluginId, version));
        }

        public static int? ReadExitCode(AppContainerProcess container)
        {
            if (container == null || container.ProcessHandle == IntPtr.Zero)
            {
                return null;
            }

            if (WaitForSingleObject(container.ProcessHandle, 1000) != 0
                || !GetExitCodeProcess(container.ProcessHandle, out uint code))
            {
                return null;
            }

            return unchecked((int)code);
        }

        public static void Terminate(AppContainerProcess container)
        {
            if (container != null && container.ProcessHandle != IntPtr.Zero)
            {
                TerminateProcess(container.ProcessHandle, 1);
            }
        }

        public static string ProfileName(string pluginId, string version)
        {
            using (var sha = SHA256.Create())
            {
                string hash = FeedSignature.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(pluginId + "\n" + version)));
                return "MoonLauncher.L1." + hash.Substring(0, 24);
            }
        }

        private static string ResolveExecutable(string hostPath, out string arguments)
        {
            string exeCandidate = Path.ChangeExtension(hostPath, ".exe");
            if (File.Exists(exeCandidate))
            {
                arguments = "--protocol 1";
                return exeCandidate;
            }

            if (hostPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                arguments = "--protocol 1";
                return hostPath;
            }

            arguments = Quote(hostPath) + " --protocol 1";
            return "dotnet.exe";
        }

        private static AppContainerProcess LaunchInContainer(IntPtr sid, bool enableNetwork, string exe, string arguments, string workingDirectory)
        {
            IntPtr attrList = IntPtr.Zero;
            IntPtr secPtr = IntPtr.Zero;
            IntPtr capsPtr = IntPtr.Zero;
            IntPtr handleListPtr = IntPtr.Zero;
            IntPtr sidCapPtr = IntPtr.Zero;
            IntPtr parentIn = IntPtr.Zero, childIn = IntPtr.Zero;
            IntPtr parentOut = IntPtr.Zero, childOut = IntPtr.Zero;
            IntPtr parentErr = IntPtr.Zero, childErr = IntPtr.Zero;
            var processInfo = new PROCESS_INFORMATION();

            try
            {
                CreatePipePair(false, out parentIn, out childIn);
                CreatePipePair(true, out parentOut, out childOut);
                CreatePipePair(true, out parentErr, out childErr);
                IntPtr[] inheritHandles = { childIn, childOut, childErr };

                var si = new STARTUPINFOEX();
                si.StartupInfo.cb = (uint)Marshal.SizeOf<STARTUPINFOEX>();
                si.StartupInfo.dwFlags = 0x00000100u;
                si.StartupInfo.hStdInput = childIn;
                si.StartupInfo.hStdOutput = childOut;
                si.StartupInfo.hStdError = childErr;

                nintSize(2, out IntPtr size);
                attrList = Marshal.AllocHGlobal(size);
                if (!InitializeProcThreadAttributeList(attrList, 2, 0, ref size))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                si.lpAttributeList = attrList;
                IntPtr capabilityArray = IntPtr.Zero;
                uint capabilityCount = 0;
                if (enableNetwork)
                {
                    sidCapPtr = StringToSid("S-1-15-3-1");
                    capabilityArray = sidCapPtr;
                    capabilityCount = 1;
                }

                var sc = new SECURITY_CAPABILITIES
                {
                    AppContainerSid = sid,
                    Capabilities = capabilityArray,
                    CapabilityCount = capabilityCount,
                    Reserved = 0,
                };
                secPtr = Marshal.AllocHGlobal(Marshal.SizeOf(sc));
                Marshal.StructureToPtr(sc, secPtr, false);
                if (!UpdateProcThreadAttribute(attrList, 0, (IntPtr)0x00020009, secPtr, (IntPtr)Marshal.SizeOf(sc), IntPtr.Zero, IntPtr.Zero))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                int handleSize = IntPtr.Size * inheritHandles.Length;
                handleListPtr = Marshal.AllocHGlobal(handleSize);
                Marshal.Copy(inheritHandles, 0, handleListPtr, inheritHandles.Length);
                if (!UpdateProcThreadAttribute(attrList, 0, (IntPtr)0x00020002, handleListPtr, (IntPtr)handleSize, IntPtr.Zero, IntPtr.Zero))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                string commandLine = Quote(exe) + " " + arguments;
                if (!CreateProcess(exe, commandLine, IntPtr.Zero, IntPtr.Zero, true, 0x00080000u | 0x08000000u, IntPtr.Zero, workingDirectory, ref si, out processInfo))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to start sandboxed L1 host process");
                }

                CloseHandle(childIn);
                CloseHandle(childOut);
                CloseHandle(childErr);
                childIn = childOut = childErr = IntPtr.Zero;
                var process = Process.GetProcessById((int)processInfo.dwProcessId);
                CloseHandle(processInfo.hThread);
                var container = new AppContainerProcess
                {
                    Process = process,
                    ProcessHandle = processInfo.hProcess,
                    StandardInput = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(parentIn, true), FileAccess.Write, 4096, false),
                    StandardOutput = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(parentOut, true), FileAccess.Read, 4096, false),
                    StandardError = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(parentErr, true), FileAccess.Read, 4096, false),
                };
                processInfo.hProcess = IntPtr.Zero;
                parentIn = parentOut = parentErr = IntPtr.Zero;
                return container;
            }
            catch
            {
                if (processInfo.hProcess != IntPtr.Zero)
                {
                    TerminateProcess(processInfo.hProcess, 1);
                    CloseHandle(processInfo.hProcess);
                    CloseHandle(processInfo.hThread);
                }

                throw;
            }
            finally
            {
                if (attrList != IntPtr.Zero) { DeleteProcThreadAttributeList(attrList); Marshal.FreeHGlobal(attrList); }
                if (secPtr != IntPtr.Zero) Marshal.FreeHGlobal(secPtr);
                if (handleListPtr != IntPtr.Zero) Marshal.FreeHGlobal(handleListPtr);
                if (sidCapPtr != IntPtr.Zero) LocalFree(sidCapPtr);
                foreach (IntPtr handle in new[] { parentIn, childIn, parentOut, childOut, parentErr, childErr })
                {
                    if (handle != IntPtr.Zero) CloseHandle(handle);
                }
            }
        }

        private static void CreatePipePair(bool parentReads, out IntPtr parentEnd, out IntPtr childEnd)
        {
            var attributes = new SECURITY_ATTRIBUTES { nLength = (uint)Marshal.SizeOf<SECURITY_ATTRIBUTES>(), bInheritHandle = true };
            IntPtr readEnd, writeEnd;
            if (!CreatePipe(out readEnd, out writeEnd, ref attributes, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            parentEnd = parentReads ? readEnd : writeEnd;
            childEnd = parentReads ? writeEnd : readEnd;
            if (!SetHandleInformation(parentEnd, 1, 0))
            {
                CloseHandle(readEnd);
                CloseHandle(writeEnd);
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        private static void GrantDirectoryAccess(IntPtr sid, string directory, bool write)
        {
            IntPtr descriptor = IntPtr.Zero;
            IntPtr newAcl = IntPtr.Zero;
            try
            {
                uint rc = GetNamedSecurityInfo(directory, 1, 4, IntPtr.Zero, IntPtr.Zero, out IntPtr existing, IntPtr.Zero, out descriptor);
                if (rc != 0)
                {
                    throw new Win32Exception((int)rc, "failed to read directory ACL: " + directory);
                }

                var trustee = new TRUSTEE_W
                {
                    pMultipleTrustee = IntPtr.Zero,
                    MultipleTrusteeOperation = 0,
                    TrusteeForm = 0,
                    TrusteeType = 2,
                    ptstrName = sid,
                };
                var entry = new EXPLICIT_ACCESS_W
                {
                    grfAccessPermissions = write ? 0x1301BFu : 0x1200A9u,
                    grfAccessMode = 2,
                    grfInheritance = 3,
                    Trustee = trustee,
                };
                rc = SetEntriesInAcl(1, ref entry, existing, out newAcl);
                if (rc != 0)
                {
                    throw new Win32Exception((int)rc, "failed to build AppContainer ACL: " + directory + " (win32 " + rc + ")");
                }

                rc = SetNamedSecurityInfo(directory, 1, 4, IntPtr.Zero, IntPtr.Zero, newAcl, IntPtr.Zero);
                if (rc != 0)
                {
                    throw new Win32Exception((int)rc, "failed to grant AppContainer access to: " + directory);
                }
            }
            finally
            {
                if (descriptor != IntPtr.Zero) LocalFree(descriptor);
                if (newAcl != IntPtr.Zero) LocalFree(newAcl);
            }
        }

        private static string SidToString(IntPtr sid)
        {
            if (!ConvertSidToStringSid(sid, out IntPtr text))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                return Marshal.PtrToStringUni(text);
            }
            finally
            {
                LocalFree(text);
            }
        }

        private static IntPtr StringToSid(string value)
        {
            if (!ConvertStringSidToSid(value, out IntPtr sid))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            return sid;
        }

        private static void nintSize(int count, out IntPtr size)
        {
            size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, count, 0, ref size);
        }

        private static string Quote(string value)
        {
            var builder = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\')
                {
                    slashes++;
                    continue;
                }

                if (c == '"')
                {
                    builder.Append('\\', slashes * 2 + 1);
                    builder.Append('"');
                }
                else
                {
                    builder.Append('\\', slashes);
                    builder.Append(c);
                }

                slashes = 0;
            }

            builder.Append('\\', slashes * 2);
            builder.Append('"');
            return builder.ToString();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SECURITY_ATTRIBUTES { public uint nLength; public IntPtr lpSecurityDescriptor; public bool bInheritHandle; }

        [StructLayout(LayoutKind.Sequential)]
        private struct STARTUPINFOEX { public STARTUPINFO StartupInfo; public IntPtr lpAttributeList; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public uint cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public uint dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public ushort wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SECURITY_CAPABILITIES { public IntPtr AppContainerSid; public IntPtr Capabilities; public uint CapabilityCount; public uint Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public uint dwProcessId, dwThreadId; }

        [StructLayout(LayoutKind.Sequential)]
        private struct TRUSTEE_W { public IntPtr pMultipleTrustee; public uint MultipleTrusteeOperation; public uint TrusteeForm; public uint TrusteeType; public IntPtr ptstrName; }

        [StructLayout(LayoutKind.Sequential)]
        private struct EXPLICIT_ACCESS_W { public uint grfAccessPermissions; public uint grfAccessMode; public uint grfInheritance; public TRUSTEE_W Trustee; }

        [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
        private static extern int CreateAppContainerProfile(string name, string display, string description, IntPtr capabilities, uint count, out IntPtr sid);

        [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
        private static extern int DeleteAppContainerProfile(string name);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ConvertSidToStringSid(IntPtr sid, out IntPtr text);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ConvertStringSidToSid(string text, out IntPtr sid);

        [DllImport("advapi32.dll")]
        private static extern IntPtr FreeSid(IntPtr sid);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetNamedSecurityInfo(string name, int objectType, uint info, IntPtr owner, IntPtr group, out IntPtr dacl, IntPtr sacl, out IntPtr securityDescriptor);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint SetNamedSecurityInfo(string name, int objectType, uint info, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);

        [DllImport("advapi32.dll")]
        private static extern uint SetEntriesInAcl(uint count, ref EXPLICIT_ACCESS_W entries, IntPtr oldAcl, out IntPtr newAcl);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr ptr);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CreatePipe(out IntPtr readPipe, out IntPtr writePipe, ref SECURITY_ATTRIBUTES attributes, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

        [DllImport("kernel32.dll")]
        private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);

        [DllImport("kernel32.dll")]
        private static extern void DeleteProcThreadAttributeList(IntPtr list);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string application, string command, IntPtr processAttrs, IntPtr threadAttrs, bool inherit, uint flags, IntPtr environment, string workingDirectory, ref STARTUPINFOEX startup, out PROCESS_INFORMATION process);

        [DllImport("kernel32.dll")]
        private static extern bool TerminateProcess(IntPtr process, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CloseHandle(IntPtr handle);
    }
}
