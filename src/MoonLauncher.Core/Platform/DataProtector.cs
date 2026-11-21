using System;
using System.Runtime.InteropServices;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Platform
{
    // DPAPI 是 Windows 独占。net8 的 ProtectedData 托管类型在 WindowsDesktop 共享框架里，Avalonia 进程拿不到，
    // crypt32 的 CryptProtectData 两个框架都在，行为一致
    public static class DataProtector
    {
        private const uint CryptProtectUiForbidden = 0x1;

        // 调失败（非 Windows / 跨用户）返回 false，调用方决定降级策略
        public static bool TryProtect(byte[] plain, byte[] entropy, out byte[] cipher)
        {
            return TryCrypt(true, plain, entropy, out cipher);
        }

        public static bool TryUnprotect(byte[] cipher, byte[] entropy, out byte[] plain)
        {
            return TryCrypt(false, cipher, entropy, out plain);
        }

        private static bool TryCrypt(bool protect, byte[] input, byte[] entropy, out byte[] output)
        {
            output = null;
            if (!PlatformInfo.IsWindows)
            {
                Log.Warn("credential protection is unavailable on this platform");
                return false;
            }

            if (input.Length == 0)
            {
                output = new byte[0];
                return true;
            }

            GCHandle inputHandle = GCHandle.Alloc(input, GCHandleType.Pinned);
            GCHandle entropyHandle = entropy == null ? default(GCHandle) : GCHandle.Alloc(entropy, GCHandleType.Pinned);
            try
            {
                var blobIn = new DataBlob
                {
                    cbData = (uint)input.Length,
                    pbData = inputHandle.AddrOfPinnedObject(),
                };
                var blobEntropy = new DataBlob
                {
                    cbData = entropy == null ? 0 : (uint)entropy.Length,
                    pbData = entropyHandle.IsAllocated ? entropyHandle.AddrOfPinnedObject() : IntPtr.Zero,
                };
                var blobOut = new DataBlob();

                bool ok = protect
                    ? CryptProtectData(ref blobIn, null, ref blobEntropy, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, ref blobOut)
                    : CryptUnprotectData(ref blobIn, IntPtr.Zero, ref blobEntropy, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, ref blobOut);
                if (!ok)
                {
                    Log.Warn("credential protection failed, error " + Marshal.GetLastWin32Error());
                    return false;
                }

                output = new byte[blobOut.cbData];
                Marshal.Copy(blobOut.pbData, output, 0, (int)blobOut.cbData);
                LocalFree(blobOut.pbData);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("credential protection failed: " + ex.Message);
                return false;
            }
            finally
            {
                inputHandle.Free();
                if (entropyHandle.IsAllocated)
                {
                    entropyHandle.Free();
                }
            }
        }

        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectData(ref DataBlob dataIn, string description, ref DataBlob optionalEntropy, IntPtr reserved, IntPtr promptStruct, uint flags, ref DataBlob dataOut);

        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, ref DataBlob optionalEntropy, IntPtr reserved, IntPtr promptStruct, uint flags, ref DataBlob dataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public uint cbData;
            public IntPtr pbData;
        }
    }
}
