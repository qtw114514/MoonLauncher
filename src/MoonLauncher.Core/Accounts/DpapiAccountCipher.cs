using System;
using System.Text;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Accounts
{
    // Windows 用 DPAPI（绑定当前用户）；其余平台 DataProtector 返回 false，这里原样透传
    public sealed class DpapiAccountCipher : IAccountCipher
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MoonLauncher.Accounts.v1");

        public bool TryProtect(string plainText, out string protectedText)
        {
            protectedText = null;
            if (plainText == null)
            {
                return false;
            }

            byte[] cipher;
            if (!DataProtector.TryProtect(Encoding.UTF8.GetBytes(plainText), Entropy, out cipher))
            {
                return false;
            }

            protectedText = Convert.ToBase64String(cipher);
            return true;
        }

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            plainText = null;
            if (protectedText == null)
            {
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(protectedText);
            }
            catch (FormatException)
            {
                return false;
            }

            byte[] plain;
            if (!DataProtector.TryUnprotect(bytes, Entropy, out plain))
            {
                return false;
            }

            plainText = Encoding.UTF8.GetString(plain);
            return true;
        }
    }
}
