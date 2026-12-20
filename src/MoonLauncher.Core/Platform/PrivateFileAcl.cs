using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MoonLauncher.Core.Platform
{
    public static class PrivateFileAcl
    {
        private const uint TokenQuery = 0x0008;
        private const int TokenUserClass = 1;
        private const int SeFileObject = 1;
        private const uint DaclSecurityInformation = 0x00000004;
        private const uint ProtectedDaclSecurityInformation = 0x80000000;
        private const uint SddlRevision = 1;

        public static void RestrictToCurrentUser(string path)
        {
            if (!PlatformInfo.IsWindows)
            {
                return;
            }

            IntPtr token = IntPtr.Zero;
            IntPtr tokenBuffer = IntPtr.Zero;
            IntPtr sidString = IntPtr.Zero;
            IntPtr descriptor = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out token))
                {
                    throw new IOException("OpenProcessToken failed: " + Marshal.GetLastWin32Error());
                }

                uint needed;
                GetTokenInformation(token, TokenUserClass, IntPtr.Zero, 0, out needed);
                if (needed == 0)
                {
                    throw new IOException("GetTokenInformation size failed: " + Marshal.GetLastWin32Error());
                }

                tokenBuffer = Marshal.AllocHGlobal((int)needed);
                if (!GetTokenInformation(token, TokenUserClass, tokenBuffer, needed, out needed))
                {
                    throw new IOException("GetTokenInformation failed: " + Marshal.GetLastWin32Error());
                }

                IntPtr sid = Marshal.ReadIntPtr(tokenBuffer);
                if (!ConvertSidToStringSid(sid, out sidString))
                {
                    throw new IOException("ConvertSidToStringSid failed: " + Marshal.GetLastWin32Error());
                }

                string sidText = Marshal.PtrToStringUni(sidString);
                string sddl = "D:P(A;;FA;;;" + sidText + ")";
                if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, SddlRevision, out descriptor, IntPtr.Zero))
                {
                    throw new IOException("SDDL conversion failed: " + Marshal.GetLastWin32Error());
                }

                bool present;
                bool defaulted;
                IntPtr dacl;
                if (!GetSecurityDescriptorDacl(descriptor, out present, out dacl, out defaulted) || !present)
                {
                    throw new IOException("GetSecurityDescriptorDacl failed: " + Marshal.GetLastWin32Error());
                }

                uint result = SetNamedSecurityInfo(path, SeFileObject, DaclSecurityInformation | ProtectedDaclSecurityInformation, IntPtr.Zero, IntPtr.Zero, dacl, IntPtr.Zero);
                if (result != 0)
                {
                    throw new IOException("SetNamedSecurityInfo failed: " + result);
                }
            }
            catch
            {
                TryDelete(path);
                throw;
            }
            finally
            {
                if (descriptor != IntPtr.Zero) LocalFree(descriptor);
                if (sidString != IntPtr.Zero) LocalFree(sidString);
                if (tokenBuffer != IntPtr.Zero) Marshal.FreeHGlobal(tokenBuffer);
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr tokenHandle, int informationClass, IntPtr tokenInformation, uint tokenInformationLength, out uint returnLength);

        [DllImport("advapi32.dll", EntryPoint = "ConvertSidToStringSidW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ConvertSidToStringSid(IntPtr sid, out IntPtr stringSid);

        [DllImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string stringSecurityDescriptor, uint stringSdRevision, out IntPtr securityDescriptor, IntPtr securityDescriptorSize);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetSecurityDescriptorDacl(IntPtr securityDescriptor, out bool daclPresent, out IntPtr dacl, out bool daclDefaulted);

        [DllImport("advapi32.dll", EntryPoint = "SetNamedSecurityInfoW", CharSet = CharSet.Unicode)]
        private static extern uint SetNamedSecurityInfo(string objectName, int objectType, uint securityInfo, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
    }
}
