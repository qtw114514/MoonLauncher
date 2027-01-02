using System;
using System.Text;

namespace MoonLauncher.Plugins.L1.Wasm
{
    internal sealed class WasmBinaryReader
    {
        private readonly byte[] _data;
        private readonly int _end;
        private int _pos;

        public WasmBinaryReader(byte[] data)
            : this(data, 0, data == null ? 0 : data.Length)
        {
        }

        public WasmBinaryReader(byte[] data, int start, int length)
        {
            _data = data ?? throw new ArgumentNullException("data");
            if (start < 0 || length < 0 || start + length > data.Length)
            {
                throw new WasmTrapException("invalid wasm buffer slice");
            }

            _pos = start;
            _end = start + length;
        }

        public int Position
        {
            get { return _pos; }
            set
            {
                if (value < 0 || value > _end)
                {
                    throw new WasmTrapException("wasm reader seek out of bounds");
                }

                _pos = value;
            }
        }

        public int End
        {
            get { return _end; }
        }

        public int Remaining
        {
            get { return _end - _pos; }
        }

        public byte ReadByte()
        {
            if (_pos >= _end)
            {
                throw new WasmTrapException("unexpected end of wasm binary");
            }

            return _data[_pos++];
        }

        public byte[] ReadBytes(int count)
        {
            if (count < 0 || _pos + count > _end)
            {
                throw new WasmTrapException("unexpected end of wasm binary");
            }

            byte[] result = new byte[count];
            if (count > 0)
            {
                Buffer.BlockCopy(_data, _pos, result, 0, count);
                _pos += count;
            }

            return result;
        }

        public uint ReadU32()
        {
            uint result = 0;
            int shift = 0;
            while (true)
            {
                byte b = ReadByte();
                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    return result;
                }

                shift += 7;
                if (shift >= 35)
                {
                    throw new WasmTrapException("invalid LEB128 u32");
                }
            }
        }

        public int ReadI32()
        {
            int result = 0;
            int shift = 0;
            byte b;
            do
            {
                b = ReadByte();
                result |= (b & 0x7F) << shift;
                shift += 7;
                if (shift > 35)
                {
                    throw new WasmTrapException("invalid LEB128 i32");
                }
            }
            while ((b & 0x80) != 0);

            if (shift < 32 && (b & 0x40) != 0)
            {
                result |= -1 << shift;
            }

            return result;
        }

        public long ReadI64()
        {
            long result = 0;
            int shift = 0;
            byte b;
            do
            {
                b = ReadByte();
                result |= (long)(b & 0x7F) << shift;
                shift += 7;
                if (shift > 70)
                {
                    throw new WasmTrapException("invalid LEB128 i64");
                }
            }
            while ((b & 0x80) != 0);

            if (shift < 64 && (b & 0x40) != 0)
            {
                result |= -1L << shift;
            }

            return result;
        }

        public float ReadF32()
        {
            byte[] bytes = ReadBytes(4);
            return BitConverter.ToSingle(bytes, 0);
        }

        public double ReadF64()
        {
            byte[] bytes = ReadBytes(8);
            return BitConverter.ToDouble(bytes, 0);
        }

        public string ReadName()
        {
            uint length = ReadU32();
            if (length > 65536 || length > (uint)Remaining)
            {
                throw new WasmTrapException("invalid wasm name length");
            }

            byte[] bytes = ReadBytes((int)length);
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException ex)
            {
                throw new WasmTrapException("invalid UTF-8 in wasm name", ex);
            }
        }

        public WasmValueType ReadValueType()
        {
            byte raw = ReadByte();
            switch (raw)
            {
                case 0x7F: return WasmValueType.I32;
                case 0x7E: return WasmValueType.I64;
                case 0x7D: return WasmValueType.F32;
                case 0x7C: return WasmValueType.F64;
                default: throw new WasmTrapException("unsupported wasm value type: 0x" + raw.ToString("X2"));
            }
        }

        public void ReadLimits(out int min, out int? max)
        {
            byte flags = ReadByte();
            min = checked((int)ReadU32());
            if ((flags & 0x01) != 0)
            {
                max = checked((int)ReadU32());
            }
            else
            {
                max = null;
            }
        }

        public byte[] ReadConstExpr()
        {
            int start = _pos;
            while (true)
            {
                byte op = ReadByte();
                switch (op)
                {
                    case 0x0B:
                        int len = _pos - start;
                        byte[] expr = new byte[len];
                        Buffer.BlockCopy(_data, start, expr, 0, len);
                        return expr;
                    case 0x41:
                        ReadI32();
                        break;
                    case 0x42:
                        ReadI64();
                        break;
                    case 0x43:
                        ReadBytes(4);
                        break;
                    case 0x44:
                        ReadBytes(8);
                        break;
                    case 0x23:
                        ReadU32();
                        break;
                    default:
                        throw new WasmTrapException("unsupported constant expression opcode: 0x" + op.ToString("X2"));
                }
            }
        }
    }
}
