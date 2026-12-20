#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MoonLauncher.PluginHost;

internal static class HostSandbox
{
    public static void Apply(IReadOnlyList<string> networkDomains, string privateDirectory, string assemblyPath, int maximumMemoryMb)
    {
        if (OperatingSystem.IsWindows())
        {
            ApplyWindows(maximumMemoryMb);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            ApplyLinux(maximumMemoryMb, networkDomains, privateDirectory, assemblyPath);
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            ApplyMacOs(maximumMemoryMb, privateDirectory, assemblyPath);
            return;
        }

        throw new PlatformNotSupportedException("no native L1 sandbox backend is available for this OS");
    }

    [SupportedOSPlatform("windows")]
    private static void ApplyWindows(int maximumMemoryMb)
    {
        if (!IsAppContainerProcess())
        {
            throw new PlatformNotSupportedException("L1 host process must run inside a Windows AppContainer");
        }

        nint job = CreateJobObject(nint.Zero, null);
        if (job == nint.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to create L1 sandbox job object");
        }

        try
        {
            var info = new JobObjectExtendedLimitInformation
            {
                BasicLimitInformation = new JobObjectBasicLimitInformation
                {
                    LimitFlags = JobObjectLimitKillOnJobClose | JobObjectLimitActiveProcess | JobObjectLimitProcessMemory,
                    ActiveProcessLimit = 1,
                },
                ProcessMemoryLimit = (nuint)(maximumMemoryMb * 1024L * 1024L),
            };
            if (!SetInformationJobObject(job, JobObjectInfoClass.ExtendedLimitInformation, ref info, (uint)Marshal.SizeOf(info)))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to configure L1 sandbox job limits");
            }

            var ui = new JobObjectBasicUiRestrictions { UIRestrictionsClass = JobObjectUiLimitAll };
            if (!SetInformationJobObject(job, JobObjectInfoClass.BasicUiRestrictions, ref ui, (uint)Marshal.SizeOf(ui)))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to configure L1 sandbox UI restrictions");
            }

            nint current = GetCurrentProcess();
            if (!AssignProcessToJobObject(job, current))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to place L1 host into its sandbox job");
            }

            if (!IsProcessInJob(current, job, out bool assigned) || !assigned)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "L1 host process is not confined to its sandbox job");
            }
        }
        catch
        {
            CloseHandle(job);
            throw;
        }
    }

    private static void ApplyLinux(int maximumMemoryMb, IReadOnlyList<string> networkDomains, string privateDirectory, string assemblyPath)
    {
        if (Prctl(PrSetNoNewPrivs, 1, 0, 0, 0) != 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to set no_new_privs for Linux L1 host");
        }

        ApplyLinuxLandlock(privateDirectory, assemblyPath);
        ApplyLinuxSeccomp();
    }

    private static void ApplyLinuxLandlock(string privateDirectory, string assemblyPath)
    {
        long abi = Syscall(SysLandlockCreateRuleset, IntPtr.Zero, 0, 1);
        if (abi < 1)
        {
            throw new Win32Exception((int)-abi, "Linux kernel does not support Landlock LSM; refusing unsandboxed L1");
        }

        const ulong fsAccess = 0x1FFF;
        var ruleset = new LandlockRulesetAttr { HandledAccessFs = fsAccess };
        int rulesetFd = (int)Syscall(SysLandlockCreateRuleset, ref ruleset, (nuint)Marshal.SizeOf(ruleset), 0);
        if (rulesetFd < 0)
        {
            throw new Win32Exception(rulesetFd, "failed to create Landlock ruleset");
        }

        try
        {
            foreach (string path in new[] { "/usr", "/lib", "/lib64", "/etc", AppContext.BaseDirectory, Path.GetDirectoryName(assemblyPath)! })
            {
                if (Directory.Exists(path))
                {
                    AddLandlockPath(rulesetFd, path, 0x0005);
                }
            }

            AddLandlockPath(rulesetFd, privateDirectory, fsAccess);
            if (Syscall(SysLandlockRestrictSelf, rulesetFd, 0, 0) != 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to restrict L1 host with Landlock");
            }
        }
        finally
        {
            Close(rulesetFd);
        }
    }

    private static void AddLandlockPath(int rulesetFd, string path, ulong access)
    {
        int fd = Open(path, 0x200000);
        if (fd < 0)
        {
            return;
        }

        try
        {
            var rule = new LandlockPathBeneathAttr { AllowedAccess = access, ParentFd = fd };
            if (Syscall(SysLandlockAddRule, rulesetFd, 1, ref rule, 0) != 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to add Landlock path rule: " + path);
            }
        }
        finally
        {
            Close(fd);
        }
    }

    private static void ApplyLinuxSeccomp()
    {
        Architecture architecture = RuntimeInformation.ProcessArchitecture;
        if (architecture != Architecture.X64 && architecture != Architecture.Arm64)
        {
            throw new PlatformNotSupportedException("Linux L1 seccomp sandbox supports only x64 and arm64");
        }

        SockFilter[] filters = BuildSeccompFilters(architecture == Architecture.Arm64);
        IntPtr buffer = Marshal.AllocHGlobal(filters.Length * Marshal.SizeOf<SockFilter>());
        try
        {
            for (int i = 0; i < filters.Length; i++)
            {
                Marshal.StructureToPtr(filters[i], buffer + i * Marshal.SizeOf<SockFilter>(), false);
            }

            var program = new SockFprog { Len = (ushort)filters.Length, Filter = buffer };
            if (PrctlStruct(PrSetSeccomp, 2, ref program, 0, 0) != 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to install Linux L1 seccomp filter");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    internal static SockFilter[] BuildSeccompFilters(bool arm)
    {
        uint expectedArch = arm ? 0xC00000B7u : 0xC000003Eu;
        int[] blocked = arm
            ? new[] { 221, 281, 117, 26, 198, 203 }
            : new[] { 59, 322, 57, 58, 101, 41, 42, 102 };
        const uint SeccompRetKillProcess = 0x80000000;
        const uint SeccompRetErrno = 0x00050001;
        const uint SeccompRetAllow = 0x7FFF0000;
        int count = (arm ? 5 : 7) + blocked.Length * 2;
        var filters = new SockFilter[count];
        int index = 0;
        filters[index++] = new SockFilter { Code = 0x20, Jt = 0, Jf = 0, K = 4 };
        filters[index++] = new SockFilter { Code = 0x15, Jt = 1, Jf = 0, K = expectedArch };
        filters[index++] = new SockFilter { Code = 0x06, Jt = 0, Jf = 0, K = SeccompRetKillProcess };
        filters[index++] = new SockFilter { Code = 0x20, Jt = 0, Jf = 0, K = 0 };
        if (!arm)
        {
            // Kill every x32 ABI syscall (bit 30 set), not just an exact syscall number match.
            filters[index++] = new SockFilter { Code = 0x45, Jt = 0, Jf = 1, K = 0x40000000 };
            filters[index++] = new SockFilter { Code = 0x06, Jt = 0, Jf = 0, K = SeccompRetKillProcess };
        }

        foreach (int syscallNumber in blocked)
        {
            filters[index++] = new SockFilter { Code = 0x15, Jt = 0, Jf = 1, K = (uint)syscallNumber };
            filters[index++] = new SockFilter { Code = 0x06, Jt = 0, Jf = 0, K = SeccompRetErrno };
        }

        filters[index] = new SockFilter { Code = 0x06, Jt = 0, Jf = 0, K = SeccompRetAllow };
        return filters;
    }

    private static void ApplyMacOs(int maximumMemoryMb, string privateDirectory, string assemblyPath)
    {
        ulong bytes = 2048UL * 1024UL * 1024UL;
        var limit = new RLimit { Current = bytes, Maximum = bytes };
        if (SetRLimit(RLimitAs, ref limit) != 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to apply macOS L1 address-space limit");
        }

        string profile = BuildMacOsProfile(AppContext.BaseDirectory, assemblyPath, privateDirectory);
        int code = SandboxInit(profile, 0, IntPtr.Zero, IntPtr.Zero);
        if (code != 0)
        {
            throw new Win32Exception(code, "failed to initialize macOS L1 seatbelt sandbox");
        }
    }

    internal static string BuildMacOsProfile(string baseDirectory, string assemblyPath, string privateDirectory)
    {
        string assemblyDirectory = Path.GetDirectoryName(assemblyPath)!;
        string baseRule = EscapeSeatbeltPath(baseDirectory);
        string assemblyRule = EscapeSeatbeltPath(assemblyDirectory);
        string privateRule = EscapeSeatbeltPath(privateDirectory);
        return "(version 1)(deny default)"
            + "(deny process-fork)(deny process-exec)(deny network-outbound)"
            + "(allow file-read* (subpath \"" + baseRule + "\")"
            + (string.Equals(baseRule, assemblyRule, StringComparison.Ordinal)
                ? string.Empty
                : " (subpath \"" + assemblyRule + "\")")
            + (string.Equals(baseRule, privateRule, StringComparison.Ordinal)
                ? string.Empty
                : " (subpath \"" + privateRule + "\")")
            + ")"
            + "(allow file-write* (subpath \"" + privateRule + "\"))";
    }

    private static string EscapeSeatbeltPath(string path)
    {
        return path.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    private const uint JobObjectLimitActiveProcess = 0x00000008;
    private const uint JobObjectLimitProcessMemory = 0x00000100;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private const uint JobObjectUiLimitAll = 0x0000007F;
    private const int RLimitAs = 9;

    private const uint PrSetNoNewPrivs = 38;
    private const uint PrSetSeccomp = 22;
    private const int SysLandlockCreateRuleset = 444;
    private const int SysLandlockAddRule = 445;
    private const int SysLandlockRestrictSelf = 446;

    [StructLayout(LayoutKind.Sequential)]
    private struct LandlockRulesetAttr { public ulong HandledAccessFs; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LandlockPathBeneathAttr { public ulong AllowedAccess; public int ParentFd; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SockFilter { public ushort Code; public byte Jt; public byte Jf; public uint K; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SockFprog { public ushort Len; public IntPtr Filter; }

    [DllImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static extern long Syscall(int number, IntPtr arg1, nuint arg2, long arg3);

    [DllImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static extern int Syscall(int number, ref LandlockRulesetAttr attr, nuint size, long flags);

    [DllImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static extern int Syscall(int number, int rulesetFd, int ruleType, ref LandlockPathBeneathAttr attr, long flags);

    [DllImport("libc", EntryPoint = "open", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern int Open(string pathname, int flags);

    [DllImport("libc", EntryPoint = "close", SetLastError = true)]
    private static extern int Close(int fd);

    private enum JobObjectInfoClass
    {
        ExtendedLimitInformation = 9,
        BasicUiRestrictions = 4,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicUiRestrictions
    {
        public uint UIRestrictionsClass;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateJobObject(nint lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(nint hJob, JobObjectInfoClass jobObjectInfoClass, ref JobObjectExtendedLimitInformation lpJobObjectInfo, uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(nint hJob, JobObjectInfoClass jobObjectInfoClass, ref JobObjectBasicUiRestrictions lpJobObjectInfo, uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(nint hJob, nint hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsProcessInJob(nint ProcessHandle, nint JobHandle, out bool Result);

    private static bool IsAppContainerProcess()
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x0008, out nint token))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "failed to open L1 process token");
        }

        try
        {
            if (!GetTokenInformation(token, 29, out uint value, sizeof(uint), out _))
            {
                int err = Marshal.GetLastWin32Error();
                throw new Win32Exception(err, "failed to query L1 process token isolation (win32 " + err + ")");
            }

            return value != 0;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint processHandle, uint desiredAccess, out nint tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(nint tokenHandle, int tokenInformationClass, out uint tokenInformation, uint tokenInformationLength, out uint returnLength);

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct RLimit { public ulong Current; public ulong Maximum; }

    [DllImport("libc", EntryPoint = "setrlimit", SetLastError = true)]
    private static extern int SetRLimit(int resource, ref RLimit limit);

    [DllImport("libc", EntryPoint = "prctl", SetLastError = true)]
    private static extern int Prctl(uint option, ulong arg2, ulong arg3, ulong arg4, ulong arg5);

    [DllImport("libc", EntryPoint = "prctl", SetLastError = true)]
    private static extern int PrctlStruct(uint option, ulong arg2, ref SockFprog arg3, ulong arg4, ulong arg5);

    [DllImport("libSystem.B.dylib", CharSet = CharSet.Ansi, EntryPoint = "sandbox_init")]
    private static extern int SandboxInit(string profile, int flags, IntPtr errorBuf, IntPtr reserved);
}
