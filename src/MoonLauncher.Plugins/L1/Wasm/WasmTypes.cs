using System;

namespace MoonLauncher.Plugins.L1.Wasm
{
    public enum WasmValueType : byte
    {
        Void = 0x40,
        I32 = 0x7F,
        I64 = 0x7E,
        F32 = 0x7D,
        F64 = 0x7C,
    }

    public struct WasmVal
    {
        public long Bits;

        public WasmVal(long bits)
        {
            Bits = bits;
        }

        public static WasmVal FromI32(int value)
        {
            return new WasmVal(unchecked((uint)value));
        }

        public static WasmVal FromI64(long value)
        {
            return new WasmVal(value);
        }

        public static WasmVal FromF32(float value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            return new WasmVal(unchecked((uint)BitConverter.ToInt32(bytes, 0)));
        }

        public static WasmVal FromF64(double value)
        {
            return new WasmVal(BitConverter.DoubleToInt64Bits(value));
        }

        public int I32
        {
            get { return unchecked((int)Bits); }
        }

        public uint U32
        {
            get { return unchecked((uint)Bits); }
        }

        public long I64
        {
            get { return Bits; }
        }

        public ulong U64
        {
            get { return unchecked((ulong)Bits); }
        }

        public float F32
        {
            get
            {
                byte[] bytes = BitConverter.GetBytes(unchecked((int)Bits));
                return BitConverter.ToSingle(bytes, 0);
            }
        }

        public double F64
        {
            get { return BitConverter.Int64BitsToDouble(Bits); }
        }
    }

    public sealed class WasmTrapException : Exception
    {
        public WasmTrapException(string message)
            : base(message)
        {
        }

        public WasmTrapException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    public sealed class WasmLimits
    {
        public const int PageSize = 65536;
        public const int HardMaxPages = 256;
        public const int DefaultMaxPages = 64;
        public const int DefaultMaxCallDepth = 256;
        public const int DefaultMaxOperandStack = 16384;
        public const long DefaultFuel = 5000000;
        public const int MaxModuleBytes = 8 * 1024 * 1024;

        public int MaxPages { get; set; } = DefaultMaxPages;

        public int MaxCallDepth { get; set; } = DefaultMaxCallDepth;

        public int MaxOperandStack { get; set; } = DefaultMaxOperandStack;

        public long FuelPerInvocation { get; set; } = DefaultFuel;
    }

    public sealed class WasmFunctionType
    {
        public WasmFunctionType(WasmValueType[] parameters, WasmValueType[] results)
        {
            Parameters = parameters ?? new WasmValueType[0];
            Results = results ?? new WasmValueType[0];
        }

        public WasmValueType[] Parameters { get; private set; }

        public WasmValueType[] Results { get; private set; }
    }

    public sealed class WasmImport
    {
        public string Module { get; set; }

        public string Name { get; set; }

        public byte Kind { get; set; }

        public int TypeIndex { get; set; }

        public int Min { get; set; }

        public int? Max { get; set; }

        public WasmValueType ValueType { get; set; }

        public bool Mutable { get; set; }
    }

    public sealed class WasmExport
    {
        public string Name { get; set; }

        public byte Kind { get; set; }

        public int Index { get; set; }
    }

    public sealed class WasmLocalGroup
    {
        public int Count { get; set; }

        public WasmValueType Type { get; set; }
    }

    public sealed class WasmControlTarget
    {
        public byte Opcode { get; set; }

        public int StartPc { get; set; }

        public int BodyPc { get; set; }

        public int ElsePc { get; set; }

        public int EndPc { get; set; }

        public int Arity { get; set; }
    }

    public sealed class WasmFunctionBody
    {
        public WasmValueType[] Locals { get; set; }

        public byte[] Code { get; set; }

        public System.Collections.Generic.Dictionary<int, WasmControlTarget> Controls { get; set; }
    }

    public sealed class WasmGlobalDef
    {
        public WasmValueType Type { get; set; }

        public bool Mutable { get; set; }

        public byte[] InitExpr { get; set; }
    }

    public sealed class WasmDataSegment
    {
        public int MemoryIndex { get; set; }

        public byte[] OffsetExpr { get; set; }

        public byte[] Data { get; set; }
    }

    public sealed class WasmElementSegment
    {
        public int TableIndex { get; set; }

        public byte[] OffsetExpr { get; set; }

        public int[] FunctionIndices { get; set; }
    }

    public sealed class WasmMemory
    {
        private byte[] _data;
        private int _pages;
        private readonly int _maxPages;

        public WasmMemory(int initialPages, int maxPages)
        {
            int cap = Math.Min(Math.Max(1, maxPages), WasmLimits.HardMaxPages);
            if (initialPages < 0 || initialPages > cap)
            {
                throw new WasmTrapException("initial memory exceeds configured page limit");
            }

            _pages = initialPages;
            _maxPages = cap;
            _data = new byte[initialPages * WasmLimits.PageSize];
        }

        public int Pages
        {
            get { return _pages; }
        }

        public int ByteLength
        {
            get { return _data.Length; }
        }

        public byte[] RawBytes
        {
            get { return _data; }
        }

        public int Grow(int delta)
        {
            if (delta < 0)
            {
                return -1;
            }

            int previous = _pages;
            long next = (long)previous + delta;
            if (next > _maxPages)
            {
                return -1;
            }

            byte[] expanded = new byte[next * WasmLimits.PageSize];
            Buffer.BlockCopy(_data, 0, expanded, 0, _data.Length);
            _data = expanded;
            _pages = (int)next;
            return previous;
        }

        public void EnsureRange(long address, int length)
        {
            if (address < 0 || length < 0 || address + length > _data.Length)
            {
                throw new WasmTrapException("out of bounds memory access");
            }
        }

        public void WriteBytes(int address, byte[] source, int sourceOffset, int count)
        {
            EnsureRange(address, count);
            if (count > 0)
            {
                Buffer.BlockCopy(source, sourceOffset, _data, address, count);
            }
        }

        public byte[] ReadBytes(int address, int count)
        {
            EnsureRange(address, count);
            byte[] copy = new byte[count];
            if (count > 0)
            {
                Buffer.BlockCopy(_data, address, copy, 0, count);
            }

            return copy;
        }
    }
}
