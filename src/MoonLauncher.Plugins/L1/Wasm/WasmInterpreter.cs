using System;
using System.Collections.Generic;
using System.Text;

namespace MoonLauncher.Plugins.L1.Wasm
{
    public delegate WasmVal[] WasmHostFunction(WasmInterpreter instance, WasmVal[] args);

    public sealed class WasmInterpreter
    {
        private readonly WasmModule _module;
        private readonly WasmLimits _limits;
        private readonly WasmHostFunction[] _importedFunctions;
        private readonly WasmVal[] _globals;
        private readonly int[] _table;
        private readonly Dictionary<string, WasmExport> _exports = new Dictionary<string, WasmExport>(StringComparer.Ordinal);
        private WasmMemory _memory;
        private WasmVal[] _stack;
        private int _sp;
        private long _fuel;
        private int _callDepth;

        public WasmInterpreter(
            WasmModule module,
            Func<string, string, WasmHostFunction> importResolver = null,
            WasmLimits limits = null)
        {
            _module = module ?? throw new ArgumentNullException("module");
            _limits = limits ?? new WasmLimits();
            _stack = new WasmVal[_limits.MaxOperandStack];
            _importedFunctions = new WasmHostFunction[module.ImportedFunctionCount];

            int funcImportIdx = 0;
            for (int i = 0; i < module.Imports.Length; i++)
            {
                WasmImport import = module.Imports[i];
                if (import.Kind != 0)
                {
                    continue;
                }

                WasmHostFunction handler = importResolver != null ? importResolver(import.Module, import.Name) : null;
                if (handler == null)
                {
                    throw new WasmTrapException("missing wasm host import: " + import.Module + "." + import.Name);
                }

                _importedFunctions[funcImportIdx++] = handler;
            }

            if (module.HasMemory)
            {
                int maxPages = module.MemoryMax.HasValue
                    ? Math.Min(module.MemoryMax.Value, _limits.MaxPages)
                    : _limits.MaxPages;
                _memory = new WasmMemory(module.MemoryMin, maxPages);
            }

            _globals = new WasmVal[module.Globals.Length];
            for (int i = 0; i < module.Globals.Length; i++)
            {
                _globals[i] = EvaluateConstExpr(module.Globals[i].InitExpr);
            }

            if (module.HasTable)
            {
                _table = new int[module.TableMin];
                for (int i = 0; i < _table.Length; i++)
                {
                    _table[i] = -1;
                }

                for (int i = 0; i < module.Elements.Length; i++)
                {
                    WasmElementSegment seg = module.Elements[i];
                    int offset = EvaluateConstExpr(seg.OffsetExpr).I32;
                    if (offset < 0 || offset + seg.FunctionIndices.Length > _table.Length)
                    {
                        throw new WasmTrapException("wasm element segment out of table bounds");
                    }

                    Array.Copy(seg.FunctionIndices, 0, _table, offset, seg.FunctionIndices.Length);
                }
            }
            else
            {
                _table = new int[0];
            }

            for (int i = 0; i < module.DataSegments.Length; i++)
            {
                if (_memory == null)
                {
                    throw new WasmTrapException("wasm data segment requires memory");
                }

                WasmDataSegment seg = module.DataSegments[i];
                int offset = EvaluateConstExpr(seg.OffsetExpr).I32;
                _memory.WriteBytes(offset, seg.Data, 0, seg.Data.Length);
            }

            for (int i = 0; i < module.Exports.Length; i++)
            {
                _exports[module.Exports[i].Name] = module.Exports[i];
            }

            if (module.StartFunctionIndex.HasValue)
            {
                ResetBudget();
                InvokeFunctionIndex(module.StartFunctionIndex.Value, new WasmVal[0]);
            }
        }

        public WasmMemory Memory
        {
            get { return _memory; }
        }

        public long RemainingFuel
        {
            get { return _fuel; }
        }

        public bool HasExport(string name, byte kind)
        {
            WasmExport exp;
            return _exports.TryGetValue(name, out exp) && exp.Kind == kind;
        }

        public WasmVal[] Invoke(string exportName, params WasmVal[] args)
        {
            WasmExport exp;
            if (!_exports.TryGetValue(exportName, out exp) || exp.Kind != 0)
            {
                throw new WasmTrapException("wasm export function not found: " + exportName);
            }

            ResetBudget();
            return InvokeFunctionIndex(exp.Index, args ?? new WasmVal[0]);
        }

        public WasmVal[] InvokeNested(string exportName, params WasmVal[] args)
        {
            WasmExport exp;
            if (!_exports.TryGetValue(exportName, out exp) || exp.Kind != 0)
            {
                throw new WasmTrapException("wasm export function not found: " + exportName);
            }

            return InvokeFunctionIndex(exp.Index, args ?? new WasmVal[0]);
        }

        public string ReadUtf8(int ptr, int length)
        {
            byte[] bytes = RequireMemory().ReadBytes(ptr, length);
            return new UTF8Encoding(false, true).GetString(bytes);
        }

        public byte[] ReadBytes(int ptr, int length)
        {
            return RequireMemory().ReadBytes(ptr, length);
        }

        public void WriteBytes(int ptr, byte[] data)
        {
            RequireMemory().WriteBytes(ptr, data, 0, data.Length);
        }

        public int AllocateAndWriteUtf8(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            WasmVal[] res = _callDepth > 0
                ? InvokeNested("ml_alloc", WasmVal.FromI32(bytes.Length))
                : Invoke("ml_alloc", WasmVal.FromI32(bytes.Length));
            int ptr = res.Length > 0 ? res[0].I32 : 0;
            if (bytes.Length > 0)
            {
                if (ptr <= 0)
                {
                    throw new WasmTrapException("guest allocator returned invalid pointer");
                }

                WriteBytes(ptr, bytes);
            }

            return ptr;
        }

        private void ResetBudget()
        {
            _fuel = _limits.FuelPerInvocation;
            _callDepth = 0;
            _sp = 0;
        }

        private WasmVal[] InvokeFunctionIndex(int functionIndex, WasmVal[] args)
        {
            if (functionIndex < 0)
            {
                throw new WasmTrapException("invalid wasm function index");
            }

            if (functionIndex < _module.ImportedFunctionCount)
            {
                return _importedFunctions[functionIndex](this, args) ?? new WasmVal[0];
            }

            if (_callDepth >= _limits.MaxCallDepth)
            {
                throw new WasmTrapException("wasm call stack overflow");
            }

            int localFuncIndex = functionIndex - _module.ImportedFunctionCount;
            if (localFuncIndex >= _module.Bodies.Length)
            {
                throw new WasmTrapException("wasm function index out of range");
            }

            WasmFunctionType funcType = _module.Types[_module.FunctionTypeIndices[localFuncIndex]];
            WasmFunctionBody body = _module.Bodies[localFuncIndex];
            if (args.Length != funcType.Parameters.Length)
            {
                throw new WasmTrapException("wasm argument count mismatch");
            }

            var locals = new WasmVal[funcType.Parameters.Length + body.Locals.Length];
            for (int i = 0; i < args.Length; i++)
            {
                locals[i] = args[i];
            }

            int savedSp = _sp;
            _callDepth++;
            try
            {
                ExecuteBody(body, funcType.Results.Length, locals, savedSp);
                int resultCount = funcType.Results.Length;
                var results = new WasmVal[resultCount];
                for (int i = resultCount - 1; i >= 0; i--)
                {
                    results[i] = Pop();
                }

                _sp = savedSp;
                return results;
            }
            finally
            {
                _callDepth--;
            }
        }

        private void ExecuteBody(WasmFunctionBody body, int returnArity, WasmVal[] locals, int baseSp)
        {
            byte[] code = body.Code;
            var reader = new WasmBinaryReader(code);
            var labels = new List<LabelFrame>(16);
            labels.Add(new LabelFrame
            {
                Opcode = 0x02,
                StackHeight = baseSp,
                Arity = returnArity,
                TargetPc = code.Length,
                IsFunction = true,
            });

            while (reader.Remaining > 0)
            {
                if (--_fuel <= 0)
                {
                    throw new WasmTrapException("wasm fuel exhausted");
                }

                int pc = reader.Position;
                byte op = reader.ReadByte();
                switch (op)
                {
                    case 0x00:
                        throw new WasmTrapException("wasm unreachable trap");
                    case 0x01:
                        break;
                    case 0x02:
                    case 0x03:
                    {
                        WasmControlTarget target = body.Controls[pc];
                        reader.Position = target.BodyPc;
                        labels.Add(new LabelFrame
                        {
                            Opcode = op,
                            StackHeight = _sp,
                            Arity = target.Arity,
                            TargetPc = op == 0x03 ? target.BodyPc : target.EndPc,
                        });
                        break;
                    }
                    case 0x04:
                    {
                        WasmControlTarget target = body.Controls[pc];
                        int cond = Pop().I32;
                        if (cond != 0)
                        {
                            reader.Position = target.BodyPc;
                            labels.Add(new LabelFrame
                            {
                                Opcode = op,
                                StackHeight = _sp,
                                Arity = target.Arity,
                                TargetPc = target.EndPc,
                            });
                        }
                        else if (target.ElsePc >= 0)
                        {
                            reader.Position = target.ElsePc;
                            labels.Add(new LabelFrame
                            {
                                Opcode = op,
                                StackHeight = _sp,
                                Arity = target.Arity,
                                TargetPc = target.EndPc,
                            });
                        }
                        else
                        {
                            reader.Position = target.EndPc;
                        }

                        break;
                    }
                    case 0x05:
                    {
                        WasmControlTarget target = body.Controls[pc];
                        labels.RemoveAt(labels.Count - 1);
                        reader.Position = target.EndPc;
                        break;
                    }
                    case 0x0B:
                    {
                        LabelFrame top = labels[labels.Count - 1];
                        labels.RemoveAt(labels.Count - 1);
                        if (top.IsFunction || labels.Count == 0)
                        {
                            UnwindStack(top.StackHeight, top.Arity);
                            return;
                        }

                        break;
                    }
                    case 0x0C:
                    {
                        int depth = checked((int)reader.ReadU32());
                        if (Branch(labels, depth, reader))
                        {
                            return;
                        }

                        break;
                    }
                    case 0x0D:
                    {
                        int depth = checked((int)reader.ReadU32());
                        if (Pop().I32 != 0 && Branch(labels, depth, reader))
                        {
                            return;
                        }

                        break;
                    }
                    case 0x0E:
                    {
                        int count = checked((int)reader.ReadU32());
                        var table = new int[count];
                        for (int i = 0; i < count; i++)
                        {
                            table[i] = checked((int)reader.ReadU32());
                        }

                        int defaultDepth = checked((int)reader.ReadU32());
                        uint idx = Pop().U32;
                        int chosen = idx < (uint)count ? table[idx] : defaultDepth;
                        if (Branch(labels, chosen, reader))
                        {
                            return;
                        }

                        break;
                    }
                    case 0x0F:
                    {
                        LabelFrame fn = labels[0];
                        UnwindStack(fn.StackHeight, fn.Arity);
                        return;
                    }
                    case 0x10:
                    {
                        int funcIdx = checked((int)reader.ReadU32());
                        CallDirect(funcIdx);
                        break;
                    }
                    case 0x11:
                    {
                        int typeIdx = checked((int)reader.ReadU32());
                        reader.ReadU32();
                        int elemIdx = Pop().I32;
                        if (elemIdx < 0 || elemIdx >= _table.Length)
                        {
                            throw new WasmTrapException("indirect call out of table bounds");
                        }

                        int funcIdx = _table[elemIdx];
                        if (funcIdx < 0)
                        {
                            throw new WasmTrapException("uninitialized indirect call element");
                        }

                        CallDirect(funcIdx, typeIdx);
                        break;
                    }
                    case 0x1A:
                        Pop();
                        break;
                    case 0x1B:
                    {
                        int cond = Pop().I32;
                        WasmVal v2 = Pop();
                        WasmVal v1 = Pop();
                        Push(cond != 0 ? v1 : v2);
                        break;
                    }
                    case 0x20:
                        Push(locals[checked((int)reader.ReadU32())]);
                        break;
                    case 0x21:
                        locals[checked((int)reader.ReadU32())] = Pop();
                        break;
                    case 0x22:
                    {
                        WasmVal value = Peek();
                        locals[checked((int)reader.ReadU32())] = value;
                        break;
                    }
                    case 0x23:
                        Push(_globals[checked((int)reader.ReadU32())]);
                        break;
                    case 0x24:
                    {
                        int gIdx = checked((int)reader.ReadU32());
                        _globals[gIdx] = Pop();
                        break;
                    }
                    case 0x28:
                        Push(WasmVal.FromI32(ReadMemI32(reader)));
                        break;
                    case 0x29:
                        Push(WasmVal.FromI64(ReadMemI64(reader)));
                        break;
                    case 0x2A:
                        Push(WasmVal.FromF32(BitConverter.ToSingle(RequireMemory().ReadBytes(ReadMemAddress(reader, 4), 4), 0)));
                        break;
                    case 0x2B:
                        Push(WasmVal.FromF64(BitConverter.ToDouble(RequireMemory().ReadBytes(ReadMemAddress(reader, 8), 8), 0)));
                        break;
                    case 0x2C:
                        Push(WasmVal.FromI32((sbyte)RequireMemory().RawBytes[ReadMemAddress(reader, 1)]));
                        break;
                    case 0x2D:
                        Push(WasmVal.FromI32(RequireMemory().RawBytes[ReadMemAddress(reader, 1)]));
                        break;
                    case 0x2E:
                        Push(WasmVal.FromI32(ReadMemI16(reader)));
                        break;
                    case 0x2F:
                        Push(WasmVal.FromI32((ushort)ReadMemI16(reader)));
                        break;
                    case 0x30:
                        Push(WasmVal.FromI64((sbyte)RequireMemory().RawBytes[ReadMemAddress(reader, 1)]));
                        break;
                    case 0x31:
                        Push(WasmVal.FromI64(RequireMemory().RawBytes[ReadMemAddress(reader, 1)]));
                        break;
                    case 0x32:
                        Push(WasmVal.FromI64(ReadMemI16(reader)));
                        break;
                    case 0x33:
                        Push(WasmVal.FromI64((ushort)ReadMemI16(reader)));
                        break;
                    case 0x34:
                        Push(WasmVal.FromI64(ReadMemI32(reader)));
                        break;
                    case 0x35:
                        Push(WasmVal.FromI64(unchecked((uint)ReadMemI32(reader))));
                        break;
                    case 0x36:
                    {
                        int v = Pop().I32;
                        WriteMemI32(reader, v);
                        break;
                    }
                    case 0x37:
                    {
                        long v = Pop().I64;
                        WriteMemI64(reader, v);
                        break;
                    }
                    case 0x38:
                    {
                        float v = Pop().F32;
                        WriteMemBytes(reader, BitConverter.GetBytes(v));
                        break;
                    }
                    case 0x39:
                    {
                        double v = Pop().F64;
                        WriteMemBytes(reader, BitConverter.GetBytes(v));
                        break;
                    }
                    case 0x3A:
                    {
                        byte v = (byte)Pop().I32;
                        RequireMemory().RawBytes[ReadMemAddress(reader, 1)] = v;
                        break;
                    }
                    case 0x3B:
                    {
                        short v = unchecked((short)Pop().I32);
                        WriteMemBytes(reader, BitConverter.GetBytes(v));
                        break;
                    }
                    case 0x3C:
                    {
                        byte v = (byte)Pop().I64;
                        RequireMemory().RawBytes[ReadMemAddress(reader, 1)] = v;
                        break;
                    }
                    case 0x3D:
                    {
                        short v = unchecked((short)Pop().I64);
                        WriteMemBytes(reader, BitConverter.GetBytes(v));
                        break;
                    }
                    case 0x3E:
                    {
                        int v = unchecked((int)Pop().I64);
                        WriteMemI32(reader, v);
                        break;
                    }
                    case 0x3F:
                        reader.ReadU32();
                        Push(WasmVal.FromI32(RequireMemory().Pages));
                        break;
                    case 0x40:
                        reader.ReadU32();
                        Push(WasmVal.FromI32(RequireMemory().Grow(Pop().I32)));
                        break;
                    case 0x41:
                        Push(WasmVal.FromI32(reader.ReadI32()));
                        break;
                    case 0x42:
                        Push(WasmVal.FromI64(reader.ReadI64()));
                        break;
                    case 0x43:
                        Push(WasmVal.FromF32(reader.ReadF32()));
                        break;
                    case 0x44:
                        Push(WasmVal.FromF64(reader.ReadF64()));
                        break;
                    case 0x45: Push(Bool(Pop().I32 == 0)); break;
                    case 0x46: { int b = Pop().I32; int a = Pop().I32; Push(Bool(a == b)); break; }
                    case 0x47: { int b = Pop().I32; int a = Pop().I32; Push(Bool(a != b)); break; }
                    case 0x48: { int b = Pop().I32; int a = Pop().I32; Push(Bool(a < b)); break; }
                    case 0x49: { uint b = Pop().U32; uint a = Pop().U32; Push(Bool(a < b)); break; }
                    case 0x4A: { int b = Pop().I32; int a = Pop().I32; Push(Bool(a > b)); break; }
                    case 0x4B: { uint b = Pop().U32; uint a = Pop().U32; Push(Bool(a > b)); break; }
                    case 0x4C: { int b = Pop().I32; int a = Pop().I32; Push(Bool(a <= b)); break; }
                    case 0x4D: { uint b = Pop().U32; uint a = Pop().U32; Push(Bool(a <= b)); break; }
                    case 0x4E: { int b = Pop().I32; int a = Pop().I32; Push(Bool(a >= b)); break; }
                    case 0x4F: { uint b = Pop().U32; uint a = Pop().U32; Push(Bool(a >= b)); break; }
                    case 0x50: Push(Bool(Pop().I64 == 0)); break;
                    case 0x51: { long b = Pop().I64; long a = Pop().I64; Push(Bool(a == b)); break; }
                    case 0x52: { long b = Pop().I64; long a = Pop().I64; Push(Bool(a != b)); break; }
                    case 0x53: { long b = Pop().I64; long a = Pop().I64; Push(Bool(a < b)); break; }
                    case 0x54: { ulong b = Pop().U64; ulong a = Pop().U64; Push(Bool(a < b)); break; }
                    case 0x55: { long b = Pop().I64; long a = Pop().I64; Push(Bool(a > b)); break; }
                    case 0x56: { ulong b = Pop().U64; ulong a = Pop().U64; Push(Bool(a > b)); break; }
                    case 0x57: { long b = Pop().I64; long a = Pop().I64; Push(Bool(a <= b)); break; }
                    case 0x58: { ulong b = Pop().U64; ulong a = Pop().U64; Push(Bool(a <= b)); break; }
                    case 0x59: { long b = Pop().I64; long a = Pop().I64; Push(Bool(a >= b)); break; }
                    case 0x5A: { ulong b = Pop().U64; ulong a = Pop().U64; Push(Bool(a >= b)); break; }
                    case 0x5B: { float b = Pop().F32; float a = Pop().F32; Push(Bool(a == b)); break; }
                    case 0x5C: { float b = Pop().F32; float a = Pop().F32; Push(Bool(a != b)); break; }
                    case 0x5D: { float b = Pop().F32; float a = Pop().F32; Push(Bool(a < b)); break; }
                    case 0x5E: { float b = Pop().F32; float a = Pop().F32; Push(Bool(a > b)); break; }
                    case 0x5F: { float b = Pop().F32; float a = Pop().F32; Push(Bool(a <= b)); break; }
                    case 0x60: { float b = Pop().F32; float a = Pop().F32; Push(Bool(a >= b)); break; }
                    case 0x61: { double b = Pop().F64; double a = Pop().F64; Push(Bool(a == b)); break; }
                    case 0x62: { double b = Pop().F64; double a = Pop().F64; Push(Bool(a != b)); break; }
                    case 0x63: { double b = Pop().F64; double a = Pop().F64; Push(Bool(a < b)); break; }
                    case 0x64: { double b = Pop().F64; double a = Pop().F64; Push(Bool(a > b)); break; }
                    case 0x65: { double b = Pop().F64; double a = Pop().F64; Push(Bool(a <= b)); break; }
                    case 0x66: { double b = Pop().F64; double a = Pop().F64; Push(Bool(a >= b)); break; }
                    case 0x67: Push(WasmVal.FromI32(Clz32(Pop().U32))); break;
                    case 0x68: Push(WasmVal.FromI32(Ctz32(Pop().U32))); break;
                    case 0x69: Push(WasmVal.FromI32(PopCnt32(Pop().U32))); break;
                    case 0x6A: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(unchecked(a + b))); break; }
                    case 0x6B: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(unchecked(a - b))); break; }
                    case 0x6C: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(unchecked(a * b))); break; }
                    case 0x6D: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(DivS32(a, b))); break; }
                    case 0x6E: { uint b = Pop().U32; uint a = Pop().U32; Push(WasmVal.FromI32(unchecked((int)DivU32(a, b)))); break; }
                    case 0x6F: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(RemS32(a, b))); break; }
                    case 0x70: { uint b = Pop().U32; uint a = Pop().U32; Push(WasmVal.FromI32(unchecked((int)RemU32(a, b)))); break; }
                    case 0x71: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(a & b)); break; }
                    case 0x72: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(a | b)); break; }
                    case 0x73: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(a ^ b)); break; }
                    case 0x74: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(a << (b & 31))); break; }
                    case 0x75: { int b = Pop().I32; int a = Pop().I32; Push(WasmVal.FromI32(a >> (b & 31))); break; }
                    case 0x76: { int b = Pop().I32; uint a = Pop().U32; Push(WasmVal.FromI32(unchecked((int)(a >> (b & 31))))); break; }
                    case 0x77: { int b = Pop().I32 & 31; uint a = Pop().U32; Push(WasmVal.FromI32(unchecked((int)((a << b) | (a >> ((32 - b) & 31)))))); break; }
                    case 0x78: { int b = Pop().I32 & 31; uint a = Pop().U32; Push(WasmVal.FromI32(unchecked((int)((a >> b) | (a << ((32 - b) & 31)))))); break; }
                    case 0x79: Push(WasmVal.FromI64(Clz64(Pop().U64))); break;
                    case 0x7A: Push(WasmVal.FromI64(Ctz64(Pop().U64))); break;
                    case 0x7B: Push(WasmVal.FromI64(PopCnt64(Pop().U64))); break;
                    case 0x7C: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(unchecked(a + b))); break; }
                    case 0x7D: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(unchecked(a - b))); break; }
                    case 0x7E: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(unchecked(a * b))); break; }
                    case 0x7F: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(DivS64(a, b))); break; }
                    case 0x80: { ulong b = Pop().U64; ulong a = Pop().U64; Push(WasmVal.FromI64(unchecked((long)DivU64(a, b)))); break; }
                    case 0x81: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(RemS64(a, b))); break; }
                    case 0x82: { ulong b = Pop().U64; ulong a = Pop().U64; Push(WasmVal.FromI64(unchecked((long)RemU64(a, b)))); break; }
                    case 0x83: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(a & b)); break; }
                    case 0x84: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(a | b)); break; }
                    case 0x85: { long b = Pop().I64; long a = Pop().I64; Push(WasmVal.FromI64(a ^ b)); break; }
                    case 0x86: { int b = (int)(Pop().I64 & 63); long a = Pop().I64; Push(WasmVal.FromI64(a << b)); break; }
                    case 0x87: { int b = (int)(Pop().I64 & 63); long a = Pop().I64; Push(WasmVal.FromI64(a >> b)); break; }
                    case 0x88: { int b = (int)(Pop().I64 & 63); ulong a = Pop().U64; Push(WasmVal.FromI64(unchecked((long)(a >> b)))); break; }
                    case 0x89: { int b = (int)(Pop().I64 & 63); ulong a = Pop().U64; Push(WasmVal.FromI64(unchecked((long)((a << b) | (a >> ((64 - b) & 63)))))); break; }
                    case 0x8A: { int b = (int)(Pop().I64 & 63); ulong a = Pop().U64; Push(WasmVal.FromI64(unchecked((long)((a >> b) | (a << ((64 - b) & 63)))))); break; }
                    case 0x8B: Push(WasmVal.FromF32(Math.Abs(Pop().F32))); break;
                    case 0x8C: Push(WasmVal.FromF32(-Pop().F32)); break;
                    case 0x8D: Push(WasmVal.FromF32((float)Math.Ceiling(Pop().F32))); break;
                    case 0x8E: Push(WasmVal.FromF32((float)Math.Floor(Pop().F32))); break;
                    case 0x8F: Push(WasmVal.FromF32((float)Math.Truncate(Pop().F32))); break;
                    case 0x90: Push(WasmVal.FromF32((float)Math.Round(Pop().F32, MidpointRounding.ToEven))); break;
                    case 0x91: Push(WasmVal.FromF32((float)Math.Sqrt(Pop().F32))); break;
                    case 0x92: { float b = Pop().F32; float a = Pop().F32; Push(WasmVal.FromF32(a + b)); break; }
                    case 0x93: { float b = Pop().F32; float a = Pop().F32; Push(WasmVal.FromF32(a - b)); break; }
                    case 0x94: { float b = Pop().F32; float a = Pop().F32; Push(WasmVal.FromF32(a * b)); break; }
                    case 0x95: { float b = Pop().F32; float a = Pop().F32; Push(WasmVal.FromF32(a / b)); break; }
                    case 0x96: { float b = Pop().F32; float a = Pop().F32; Push(WasmVal.FromF32(Math.Min(a, b))); break; }
                    case 0x97: { float b = Pop().F32; float a = Pop().F32; Push(WasmVal.FromF32(Math.Max(a, b))); break; }
                    case 0x98: { float b = Pop().F32; float a = Pop().F32; Push(WasmVal.FromF32(CopySignF32(a, b))); break; }
                    case 0x99: Push(WasmVal.FromF64(Math.Abs(Pop().F64))); break;
                    case 0x9A: Push(WasmVal.FromF64(-Pop().F64)); break;
                    case 0x9B: Push(WasmVal.FromF64(Math.Ceiling(Pop().F64))); break;
                    case 0x9C: Push(WasmVal.FromF64(Math.Floor(Pop().F64))); break;
                    case 0x9D: Push(WasmVal.FromF64(Math.Truncate(Pop().F64))); break;
                    case 0x9E: Push(WasmVal.FromF64(Math.Round(Pop().F64, MidpointRounding.ToEven))); break;
                    case 0x9F: Push(WasmVal.FromF64(Math.Sqrt(Pop().F64))); break;
                    case 0xA0: { double b = Pop().F64; double a = Pop().F64; Push(WasmVal.FromF64(a + b)); break; }
                    case 0xA1: { double b = Pop().F64; double a = Pop().F64; Push(WasmVal.FromF64(a - b)); break; }
                    case 0xA2: { double b = Pop().F64; double a = Pop().F64; Push(WasmVal.FromF64(a * b)); break; }
                    case 0xA3: { double b = Pop().F64; double a = Pop().F64; Push(WasmVal.FromF64(a / b)); break; }
                    case 0xA4: { double b = Pop().F64; double a = Pop().F64; Push(WasmVal.FromF64(Math.Min(a, b))); break; }
                    case 0xA5: { double b = Pop().F64; double a = Pop().F64; Push(WasmVal.FromF64(Math.Max(a, b))); break; }
                    case 0xA6: { double b = Pop().F64; double a = Pop().F64; Push(WasmVal.FromF64(CopySignF64(a, b))); break; }
                    case 0xA7: Push(WasmVal.FromI32(unchecked((int)Pop().I64))); break;
                    case 0xA8: Push(WasmVal.FromI32(checked((int)Math.Truncate(Pop().F32)))); break;
                    case 0xA9: Push(WasmVal.FromI32(unchecked((int)checked((uint)Math.Truncate(Pop().F32))))); break;
                    case 0xAA: Push(WasmVal.FromI32(checked((int)Math.Truncate(Pop().F64)))); break;
                    case 0xAB: Push(WasmVal.FromI32(unchecked((int)checked((uint)Math.Truncate(Pop().F64))))); break;
                    case 0xAC: Push(WasmVal.FromI64(Pop().I32)); break;
                    case 0xAD: Push(WasmVal.FromI64(Pop().U32)); break;
                    case 0xAE: Push(WasmVal.FromI64(checked((long)Math.Truncate(Pop().F32)))); break;
                    case 0xAF: Push(WasmVal.FromI64(unchecked((long)checked((ulong)Math.Truncate(Pop().F32))))); break;
                    case 0xB0: Push(WasmVal.FromI64(checked((long)Math.Truncate(Pop().F64)))); break;
                    case 0xB1: Push(WasmVal.FromI64(unchecked((long)checked((ulong)Math.Truncate(Pop().F64))))); break;
                    case 0xB2: Push(WasmVal.FromF32(Pop().I32)); break;
                    case 0xB3: Push(WasmVal.FromF32(Pop().U32)); break;
                    case 0xB4: Push(WasmVal.FromF32(Pop().I64)); break;
                    case 0xB5: Push(WasmVal.FromF32(Pop().U64)); break;
                    case 0xB6: Push(WasmVal.FromF32((float)Pop().F64)); break;
                    case 0xB7: Push(WasmVal.FromF64(Pop().I32)); break;
                    case 0xB8: Push(WasmVal.FromF64(Pop().U32)); break;
                    case 0xB9: Push(WasmVal.FromF64(Pop().I64)); break;
                    case 0xBA: Push(WasmVal.FromF64(Pop().U64)); break;
                    case 0xBB: Push(WasmVal.FromF64(Pop().F32)); break;
                    case 0xBC: Push(WasmVal.FromI32(Pop().I32)); break;
                    case 0xBD: Push(WasmVal.FromI64(Pop().I64)); break;
                    case 0xBE: Push(WasmVal.FromF32(Pop().F32)); break;
                    case 0xBF: Push(WasmVal.FromF64(Pop().F64)); break;
                    case 0xC0: Push(WasmVal.FromI32((sbyte)Pop().I32)); break;
                    case 0xC1: Push(WasmVal.FromI32((short)Pop().I32)); break;
                    case 0xC2: Push(WasmVal.FromI64((sbyte)Pop().I64)); break;
                    case 0xC3: Push(WasmVal.FromI64((short)Pop().I64)); break;
                    case 0xC4: Push(WasmVal.FromI64((int)Pop().I64)); break;
                    case 0xFC:
                    {
                        uint sub = reader.ReadU32();
                        ExecutePrefixFC(sub);
                        break;
                    }
                    default:
                        throw new WasmTrapException("unsupported wasm opcode: 0x" + op.ToString("X2"));
                }
            }
        }

        private void ExecutePrefixFC(uint sub)
        {
            switch (sub)
            {
                case 0: Push(WasmVal.FromI32(SatTruncS32(Pop().F32))); break;
                case 1: Push(WasmVal.FromI32(unchecked((int)SatTruncU32(Pop().F32)))); break;
                case 2: Push(WasmVal.FromI32(SatTruncS32(Pop().F64))); break;
                case 3: Push(WasmVal.FromI32(unchecked((int)SatTruncU32(Pop().F64)))); break;
                case 4: Push(WasmVal.FromI64(SatTruncS64(Pop().F32))); break;
                case 5: Push(WasmVal.FromI64(unchecked((long)SatTruncU64(Pop().F32)))); break;
                case 6: Push(WasmVal.FromI64(SatTruncS64(Pop().F64))); break;
                case 7: Push(WasmVal.FromI64(unchecked((long)SatTruncU64(Pop().F64)))); break;
                default:
                    throw new WasmTrapException("unsupported wasm 0xFC sub-opcode: " + sub);
            }
        }

        private void CallDirect(int funcIdx, int? expectedTypeIdx = null)
        {
            int typeIdx;
            if (funcIdx < _module.ImportedFunctionCount)
            {
                int seen = 0;
                typeIdx = -1;
                for (int i = 0; i < _module.Imports.Length; i++)
                {
                    if (_module.Imports[i].Kind == 0)
                    {
                        if (seen == funcIdx)
                        {
                            typeIdx = _module.Imports[i].TypeIndex;
                            break;
                        }

                        seen++;
                    }
                }
            }
            else
            {
                int localIdx = funcIdx - _module.ImportedFunctionCount;
                if (localIdx < 0 || localIdx >= _module.FunctionTypeIndices.Length)
                {
                    throw new WasmTrapException("wasm call target out of range");
                }

                typeIdx = _module.FunctionTypeIndices[localIdx];
            }

            if (expectedTypeIdx.HasValue && expectedTypeIdx.Value != typeIdx)
            {
                throw new WasmTrapException("indirect call type mismatch");
            }

            WasmFunctionType fnType = _module.Types[typeIdx];
            int paramCount = fnType.Parameters.Length;
            var args = new WasmVal[paramCount];
            for (int i = paramCount - 1; i >= 0; i--)
            {
                args[i] = Pop();
            }

            WasmVal[] results = InvokeFunctionIndex(funcIdx, args);
            for (int i = 0; i < results.Length; i++)
            {
                Push(results[i]);
            }
        }

        private bool Branch(List<LabelFrame> labels, int depth, WasmBinaryReader reader)
        {
            int targetIdx = labels.Count - 1 - depth;
            if (targetIdx < 0)
            {
                throw new WasmTrapException("wasm branch depth out of range");
            }

            LabelFrame target = labels[targetIdx];
            if (target.Opcode == 0x03)
            {
                labels.RemoveRange(targetIdx + 1, labels.Count - targetIdx - 1);
                _sp = target.StackHeight;
                reader.Position = target.TargetPc;
                return false;
            }

            UnwindStack(target.StackHeight, target.Arity);
            labels.RemoveRange(targetIdx, labels.Count - targetIdx);
            if (target.IsFunction || labels.Count == 0)
            {
                return true;
            }

            reader.Position = target.TargetPc;
            return false;
        }

        private void UnwindStack(int height, int arity)
        {
            if (arity == 0)
            {
                _sp = height;
                return;
            }

            int srcStart = _sp - arity;
            for (int i = 0; i < arity; i++)
            {
                _stack[height + i] = _stack[srcStart + i];
            }

            _sp = height + arity;
        }

        private WasmVal EvaluateConstExpr(byte[] expr)
        {
            if (expr == null || expr.Length == 0)
            {
                return new WasmVal(0);
            }

            var reader = new WasmBinaryReader(expr);
            WasmVal value = new WasmVal(0);
            while (reader.Remaining > 0)
            {
                byte op = reader.ReadByte();
                switch (op)
                {
                    case 0x0B: return value;
                    case 0x41: value = WasmVal.FromI32(reader.ReadI32()); break;
                    case 0x42: value = WasmVal.FromI64(reader.ReadI64()); break;
                    case 0x43: value = WasmVal.FromF32(reader.ReadF32()); break;
                    case 0x44: value = WasmVal.FromF64(reader.ReadF64()); break;
                    case 0x23: value = _globals[checked((int)reader.ReadU32())]; break;
                    default: throw new WasmTrapException("unsupported const expr opcode: 0x" + op.ToString("X2"));
                }
            }

            return value;
        }

        private WasmMemory RequireMemory()
        {
            if (_memory == null)
            {
                throw new WasmTrapException("wasm module has no linear memory");
            }

            return _memory;
        }

        private int ReadMemAddress(WasmBinaryReader reader, int width)
        {
            reader.ReadU32();
            uint offset = reader.ReadU32();
            uint baseAddr = Pop().U32;
            long address = (long)baseAddr + offset;
            RequireMemory().EnsureRange(address, width);
            return (int)address;
        }

        private short ReadMemI16(WasmBinaryReader reader)
        {
            int addr = ReadMemAddress(reader, 2);
            return BitConverter.ToInt16(RequireMemory().RawBytes, addr);
        }

        private int ReadMemI32(WasmBinaryReader reader)
        {
            int addr = ReadMemAddress(reader, 4);
            return BitConverter.ToInt32(RequireMemory().RawBytes, addr);
        }

        private long ReadMemI64(WasmBinaryReader reader)
        {
            int addr = ReadMemAddress(reader, 8);
            return BitConverter.ToInt64(RequireMemory().RawBytes, addr);
        }

        private void WriteMemBytes(WasmBinaryReader reader, byte[] data)
        {
            int addr = ReadMemAddress(reader, data.Length);
            Buffer.BlockCopy(data, 0, RequireMemory().RawBytes, addr, data.Length);
        }

        private void WriteMemI32(WasmBinaryReader reader, int value)
        {
            WriteMemBytes(reader, BitConverter.GetBytes(value));
        }

        private void WriteMemI64(WasmBinaryReader reader, long value)
        {
            WriteMemBytes(reader, BitConverter.GetBytes(value));
        }

        private void Push(WasmVal value)
        {
            if (_sp >= _stack.Length)
            {
                throw new WasmTrapException("wasm operand stack overflow");
            }

            _stack[_sp++] = value;
        }

        private WasmVal Pop()
        {
            if (_sp <= 0)
            {
                throw new WasmTrapException("wasm operand stack underflow");
            }

            return _stack[--_sp];
        }

        private WasmVal Peek()
        {
            if (_sp <= 0)
            {
                throw new WasmTrapException("wasm operand stack underflow");
            }

            return _stack[_sp - 1];
        }

        private static WasmVal Bool(bool value)
        {
            return WasmVal.FromI32(value ? 1 : 0);
        }

        private static int DivS32(int a, int b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            if (a == int.MinValue && b == -1)
            {
                throw new WasmTrapException("integer overflow");
            }

            return a / b;
        }

        private static uint DivU32(uint a, uint b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            return a / b;
        }

        private static int RemS32(int a, int b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            if (a == int.MinValue && b == -1)
            {
                return 0;
            }

            return a % b;
        }

        private static uint RemU32(uint a, uint b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            return a % b;
        }

        private static long DivS64(long a, long b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            if (a == long.MinValue && b == -1)
            {
                throw new WasmTrapException("integer overflow");
            }

            return a / b;
        }

        private static ulong DivU64(ulong a, ulong b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            return a / b;
        }

        private static long RemS64(long a, long b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            if (a == long.MinValue && b == -1)
            {
                return 0;
            }

            return a % b;
        }

        private static ulong RemU64(ulong a, ulong b)
        {
            if (b == 0)
            {
                throw new WasmTrapException("integer divide by zero");
            }

            return a % b;
        }

        private static int Clz32(uint x)
        {
            int count = 0;
            if (x == 0)
            {
                return 32;
            }

            while ((x & 0x80000000u) == 0)
            {
                count++;
                x <<= 1;
            }

            return count;
        }

        private static int Ctz32(uint x)
        {
            int count = 0;
            if (x == 0)
            {
                return 32;
            }

            while ((x & 1u) == 0)
            {
                count++;
                x >>= 1;
            }

            return count;
        }

        private static int PopCnt32(uint x)
        {
            int count = 0;
            while (x != 0)
            {
                x &= x - 1;
                count++;
            }

            return count;
        }

        private static int Clz64(ulong x)
        {
            int count = 0;
            if (x == 0)
            {
                return 64;
            }

            while ((x & 0x8000000000000000UL) == 0)
            {
                count++;
                x <<= 1;
            }

            return count;
        }

        private static int Ctz64(ulong x)
        {
            int count = 0;
            if (x == 0)
            {
                return 64;
            }

            while ((x & 1UL) == 0)
            {
                count++;
                x >>= 1;
            }

            return count;
        }

        private static int PopCnt64(ulong x)
        {
            int count = 0;
            while (x != 0)
            {
                x &= x - 1;
                count++;
            }

            return count;
        }

        private static float CopySignF32(float mag, float sign)
        {
            int magBits = BitConverter.ToInt32(BitConverter.GetBytes(mag), 0) & 0x7FFFFFFF;
            int signBits = BitConverter.ToInt32(BitConverter.GetBytes(sign), 0) & unchecked((int)0x80000000);
            return BitConverter.ToSingle(BitConverter.GetBytes(magBits | signBits), 0);
        }

        private static double CopySignF64(double mag, double sign)
        {
            long magBits = BitConverter.DoubleToInt64Bits(mag) & 0x7FFFFFFFFFFFFFFFL;
            long signBits = BitConverter.DoubleToInt64Bits(sign) & unchecked((long)0x8000000000000000L);
            return BitConverter.Int64BitsToDouble(magBits | signBits);
        }

        private static int SatTruncS32(double value)
        {
            if (double.IsNaN(value)) return 0;
            if (value >= int.MaxValue) return int.MaxValue;
            if (value <= int.MinValue) return int.MinValue;
            return (int)Math.Truncate(value);
        }

        private static uint SatTruncU32(double value)
        {
            if (double.IsNaN(value) || value <= 0) return 0;
            if (value >= uint.MaxValue) return uint.MaxValue;
            return (uint)Math.Truncate(value);
        }

        private static long SatTruncS64(double value)
        {
            if (double.IsNaN(value)) return 0;
            if (value >= long.MaxValue) return long.MaxValue;
            if (value <= long.MinValue) return long.MinValue;
            return (long)Math.Truncate(value);
        }

        private static ulong SatTruncU64(double value)
        {
            if (double.IsNaN(value) || value <= 0) return 0;
            if (value >= ulong.MaxValue) return ulong.MaxValue;
            return (ulong)Math.Truncate(value);
        }

        private sealed class LabelFrame
        {
            public byte Opcode;
            public int StackHeight;
            public int Arity;
            public int TargetPc;
            public bool IsFunction;
        }
    }
}
