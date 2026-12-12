using System;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public sealed class ScaffoldingRoomCode
    {
        private const string Alphabet = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        private const int DigitCount = 16;
        private const int EncodedLength = 21;
        private const int Radix = 34;
        private const int CheckModulus = 7;
        private static readonly BigInteger MaxValue = BigInteger.Pow(Radix, DigitCount);

        private ScaffoldingRoomCode(string code, string networkName, string networkSecret, BigInteger seed)
        {
            Code = code;
            NetworkName = networkName;
            NetworkSecret = networkSecret;
            Seed = seed;
        }

        public string Code { get; private set; }

        public string NetworkName { get; private set; }

        public string NetworkSecret { get; private set; }

        internal BigInteger Seed { get; private set; }

        public static ScaffoldingRoomCode Create()
        {
            var bytes = new byte[17];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            bytes[16] = 0;
            BigInteger value = new BigInteger(bytes) % MaxValue;
            value -= value % CheckModulus;
            return FromValue(value);
        }

        public static bool TryParse(string input, out ScaffoldingRoomCode roomCode)
        {
            roomCode = null;
            if (string.IsNullOrWhiteSpace(input))
            {
                return false;
            }

            string upper = input.ToUpperInvariant();
            if (upper.Length < EncodedLength)
            {
                return false;
            }

            int lastStart = upper.Length - EncodedLength;
            for (int start = 0; start <= lastStart; start++)
            {
                if (upper[start] != 'U' || upper[start + 1] != '/')
                {
                    continue;
                }

                BigInteger value = BigInteger.Zero;
                bool valid = true;
                for (int i = 18; i >= 0; i--)
                {
                    char c = upper[start + 2 + i];
                    if (i == 4 || i == 9 || i == 14)
                    {
                        if (c != '-')
                        {
                            valid = false;
                            break;
                        }
                    }
                    else
                    {
                        int digit = LookupDigit(c);
                        if (digit < 0)
                        {
                            valid = false;
                            break;
                        }

                        value = (value * Radix) + digit;
                    }
                }

                if (valid && value % CheckModulus == 0)
                {
                    roomCode = FromValue(value);
                    return true;
                }
            }

            return false;
        }

        internal static ScaffoldingRoomCode FromValue(BigInteger seed)
        {
            var code = new StringBuilder(EncodedLength);
            code.Append("U/");
            var networkName = new StringBuilder(24);
            networkName.Append("scaffolding-mc-");
            var networkSecret = new StringBuilder(9);

            BigInteger value = seed;
            for (int i = 0; i < DigitCount; i++)
            {
                BigInteger remainder;
                value = BigInteger.DivRem(value, Radix, out remainder);
                char ch = Alphabet[(int)remainder];

                if (i == 4 || i == 8 || i == 12)
                {
                    code.Append('-');
                }

                code.Append(ch);
                if (i < 8)
                {
                    if (i == 4)
                    {
                        networkName.Append('-');
                    }

                    networkName.Append(ch);
                }
                else
                {
                    if (i == 12)
                    {
                        networkSecret.Append('-');
                    }

                    networkSecret.Append(ch);
                }
            }

            return new ScaffoldingRoomCode(code.ToString(), networkName.ToString(), networkSecret.ToString(), seed);
        }

        private static int LookupDigit(char c)
        {
            if (c == 'I')
            {
                c = '1';
            }
            else if (c == 'O')
            {
                c = '0';
            }

            return Alphabet.IndexOf(c);
        }
    }
}
