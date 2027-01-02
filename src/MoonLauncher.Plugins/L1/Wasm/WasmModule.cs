using System;
using System.Collections.Generic;

namespace MoonLauncher.Plugins.L1.Wasm
{
    public sealed class WasmModule
    {
        public WasmFunctionType[] Types { get; private set; } = new WasmFunctionType[0];

        public WasmImport[] Imports { get; private set; } = new WasmImport[0];

        public int[] FunctionTypeIndices { get; private set; } = new int[0];

        public bool HasTable { get; private set; }

        public int TableMin { get; private set; }

        public int? TableMax { get; private set; }

        public bool HasMemory { get; private set; }

        public int MemoryMin { get; private set; }

        public int? MemoryMax { get; private set; }

        public WasmGlobalDef[] Globals { get; private set; } = new WasmGlobalDef[0];

        public WasmExport[] Exports { get; private set; } = new WasmExport[0];

        public int? StartFunctionIndex { get; private set; }

        public WasmElementSegment[] Elements { get; private set; } = new WasmElementSegment[0];

        public WasmFunctionBody[] Bodies { get; private set; } = new WasmFunctionBody[0];

        public WasmDataSegment[] DataSegments { get; private set; } = new WasmDataSegment[0];

        public int ImportedFunctionCount { get; private set; }

        public static WasmModule Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 8)
            {
                throw new WasmTrapException("wasm binary is too short");
            }

            if (bytes.Length > WasmLimits.MaxModuleBytes)
            {
                throw new WasmTrapException("wasm binary exceeds maximum allowed size");
            }

            if (bytes[0] != 0x00 || bytes[1] != 0x61 || bytes[2] != 0x73 || bytes[3] != 0x6D)
            {
                throw new WasmTrapException("invalid wasm magic header");
            }

            if (bytes[4] != 0x01 || bytes[5] != 0x00 || bytes[6] != 0x00 || bytes[7] != 0x00)
            {
                throw new WasmTrapException("unsupported wasm version");
            }

            var module = new WasmModule();
            var reader = new WasmBinaryReader(bytes, 8, bytes.Length - 8);
            while (reader.Remaining > 0)
            {
                byte sectionId = reader.ReadByte();
                uint sectionSize = reader.ReadU32();
                if (sectionSize > (uint)reader.Remaining)
                {
                    throw new WasmTrapException("wasm section extends past end of file");
                }

                int sectionStart = reader.Position;
                int sectionEnd = sectionStart + (int)sectionSize;
                var sec = new WasmBinaryReader(bytes, sectionStart, (int)sectionSize);
                switch (sectionId)
                {
                    case 0:
                        break;
                    case 1:
                        module.Types = ParseTypes(sec);
                        break;
                    case 2:
                        module.Imports = ParseImports(sec);
                        int importedFuncs = 0;
                        for (int i = 0; i < module.Imports.Length; i++)
                        {
                            if (module.Imports[i].Kind == 0)
                            {
                                importedFuncs++;
                            }
                            else if (module.Imports[i].Kind == 2)
                            {
                                module.HasMemory = true;
                                module.MemoryMin = module.Imports[i].Min;
                                module.MemoryMax = module.Imports[i].Max;
                            }
                            else if (module.Imports[i].Kind == 1)
                            {
                                module.HasTable = true;
                                module.TableMin = module.Imports[i].Min;
                                module.TableMax = module.Imports[i].Max;
                            }
                        }

                        module.ImportedFunctionCount = importedFuncs;
                        break;
                    case 3:
                        module.FunctionTypeIndices = ParseFunctions(sec);
                        break;
                    case 4:
                        ParseTables(sec, module);
                        break;
                    case 5:
                        ParseMemories(sec, module);
                        break;
                    case 6:
                        module.Globals = ParseGlobals(sec);
                        break;
                    case 7:
                        module.Exports = ParseExports(sec);
                        break;
                    case 8:
                        module.StartFunctionIndex = checked((int)sec.ReadU32());
                        break;
                    case 9:
                        module.Elements = ParseElements(sec);
                        break;
                    case 10:
                        module.Bodies = ParseCode(sec, module);
                        break;
                    case 11:
                        module.DataSegments = ParseData(sec);
                        break;
                    case 12:
                        break;
                    default:
                        throw new WasmTrapException("unsupported wasm section id: " + sectionId);
                }

                reader.Position = sectionEnd;
            }

            if (module.FunctionTypeIndices.Length != module.Bodies.Length)
            {
                throw new WasmTrapException("wasm function and code section count mismatch");
            }

            return module;
        }

        private static WasmFunctionType[] ParseTypes(WasmBinaryReader sec)
        {
            int count = ReadBoundedCount(sec, 4096);
            var result = new WasmFunctionType[count];
            for (int i = 0; i < count; i++)
            {
                if (sec.ReadByte() != 0x60)
                {
                    throw new WasmTrapException("expected func type marker 0x60");
                }

                int paramCount = ReadBoundedCount(sec, 256);
                var parameters = new WasmValueType[paramCount];
                for (int p = 0; p < paramCount; p++)
                {
                    parameters[p] = sec.ReadValueType();
                }

                int resultCount = ReadBoundedCount(sec, 16);
                var results = new WasmValueType[resultCount];
                for (int r = 0; r < resultCount; r++)
                {
                    results[r] = sec.ReadValueType();
                }

                result[i] = new WasmFunctionType(parameters, results);
            }

            return result;
        }

        private static WasmImport[] ParseImports(WasmBinaryReader sec)
        {
            int count = ReadBoundedCount(sec, 1024);
            var result = new WasmImport[count];
            for (int i = 0; i < count; i++)
            {
                var import = new WasmImport
                {
                    Module = sec.ReadName(),
                    Name = sec.ReadName(),
                    Kind = sec.ReadByte(),
                };
                switch (import.Kind)
                {
                    case 0:
                        import.TypeIndex = checked((int)sec.ReadU32());
                        break;
                    case 1:
                        if (sec.ReadByte() != 0x70)
                        {
                            throw new WasmTrapException("only funcref tables are supported");
                        }

                        int tMin;
                        int? tMax;
                        sec.ReadLimits(out tMin, out tMax);
                        import.Min = tMin;
                        import.Max = tMax;
                        break;
                    case 2:
                        int mMin;
                        int? mMax;
                        sec.ReadLimits(out mMin, out mMax);
                        import.Min = mMin;
                        import.Max = mMax;
                        break;
                    case 3:
                        import.ValueType = sec.ReadValueType();
                        import.Mutable = sec.ReadByte() == 1;
                        break;
                    default:
                        throw new WasmTrapException("unsupported wasm import kind: " + import.Kind);
                }

                result[i] = import;
            }

            return result;
        }

        private static int[] ParseFunctions(WasmBinaryReader sec)
        {
            int count = ReadBoundedCount(sec, 8192);
            var result = new int[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = checked((int)sec.ReadU32());
            }

            return result;
        }

        private static void ParseTables(WasmBinaryReader sec, WasmModule module)
        {
            int count = ReadBoundedCount(sec, 4);
            for (int i = 0; i < count; i++)
            {
                if (sec.ReadByte() != 0x70)
                {
                    throw new WasmTrapException("only funcref tables are supported");
                }

                int min;
                int? max;
                sec.ReadLimits(out min, out max);
                if (i == 0)
                {
                    module.HasTable = true;
                    module.TableMin = min;
                    module.TableMax = max;
                }
            }
        }

        private static void ParseMemories(WasmBinaryReader sec, WasmModule module)
        {
            int count = ReadBoundedCount(sec, 1);
            if (count == 1)
            {
                int min;
                int? max;
                sec.ReadLimits(out min, out max);
                module.HasMemory = true;
                module.MemoryMin = min;
                module.MemoryMax = max;
            }
        }

        private static WasmGlobalDef[] ParseGlobals(WasmBinaryReader sec)
        {
            int count = ReadBoundedCount(sec, 4096);
            var result = new WasmGlobalDef[count];
            for (int i = 0; i < count; i++)
            {
                WasmValueType type = sec.ReadValueType();
                byte mut = sec.ReadByte();
                if (mut != 0 && mut != 1)
                {
                    throw new WasmTrapException("invalid wasm global mutability");
                }

                result[i] = new WasmGlobalDef
                {
                    Type = type,
                    Mutable = mut == 1,
                    InitExpr = sec.ReadConstExpr(),
                };
            }

            return result;
        }

        private static WasmExport[] ParseExports(WasmBinaryReader sec)
        {
            int count = ReadBoundedCount(sec, 4096);
            var result = new WasmExport[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = new WasmExport
                {
                    Name = sec.ReadName(),
                    Kind = sec.ReadByte(),
                    Index = checked((int)sec.ReadU32()),
                };
            }

            return result;
        }

        private static WasmElementSegment[] ParseElements(WasmBinaryReader sec)
        {
            int count = ReadBoundedCount(sec, 4096);
            var result = new WasmElementSegment[count];
            for (int i = 0; i < count; i++)
            {
                int tableIndex = checked((int)sec.ReadU32());
                byte[] offset = sec.ReadConstExpr();
                int funcCount = ReadBoundedCount(sec, 16384);
                var indices = new int[funcCount];
                for (int j = 0; j < funcCount; j++)
                {
                    indices[j] = checked((int)sec.ReadU32());
                }

                result[i] = new WasmElementSegment
                {
                    TableIndex = tableIndex,
                    OffsetExpr = offset,
                    FunctionIndices = indices,
                };
            }

            return result;
        }

        private static WasmDataSegment[] ParseData(WasmBinaryReader sec)
        {
            int count = ReadBoundedCount(sec, 4096);
            var result = new WasmDataSegment[count];
            for (int i = 0; i < count; i++)
            {
                uint flags = sec.ReadU32();
                if (flags == 0)
                {
                    byte[] offset = sec.ReadConstExpr();
                    int size = checked((int)sec.ReadU32());
                    if (size > WasmLimits.MaxModuleBytes || size > sec.Remaining)
                    {
                        throw new WasmTrapException("invalid wasm data segment size");
                    }

                    result[i] = new WasmDataSegment
                    {
                        MemoryIndex = 0,
                        OffsetExpr = offset,
                        Data = sec.ReadBytes(size),
                    };
                }
                else
                {
                    throw new WasmTrapException("unsupported wasm data segment flags: " + flags);
                }
            }

            return result;
        }

        private static WasmFunctionBody[] ParseCode(WasmBinaryReader sec, WasmModule module)
        {
            int count = ReadBoundedCount(sec, 8192);
            var result = new WasmFunctionBody[count];
            for (int i = 0; i < count; i++)
            {
                int bodySize = checked((int)sec.ReadU32());
                if (bodySize < 1 || bodySize > sec.Remaining)
                {
                    throw new WasmTrapException("invalid wasm function body size");
                }

                byte[] bodyBytes = sec.ReadBytes(bodySize);
                var bodyReader = new WasmBinaryReader(bodyBytes);
                int groupCount = ReadBoundedCount(bodyReader, 4096);
                var localTypes = new List<WasmValueType>();
                for (int g = 0; g < groupCount; g++)
                {
                    int localCount = checked((int)bodyReader.ReadU32());
                    if (localCount < 0 || localTypes.Count + localCount > 16384)
                    {
                        throw new WasmTrapException("too many locals in wasm function");
                    }

                    WasmValueType type = bodyReader.ReadValueType();
                    for (int l = 0; l < localCount; l++)
                    {
                        localTypes.Add(type);
                    }
                }

                byte[] code = bodyReader.ReadBytes(bodyReader.Remaining);
                result[i] = new WasmFunctionBody
                {
                    Locals = localTypes.ToArray(),
                    Code = code,
                    Controls = BuildControlMap(code, module),
                };
            }

            return result;
        }

        private static Dictionary<int, WasmControlTarget> BuildControlMap(byte[] code, WasmModule module)
        {
            var map = new Dictionary<int, WasmControlTarget>();
            var stack = new Stack<WasmControlTarget>();
            var reader = new WasmBinaryReader(code);
            while (reader.Remaining > 0)
            {
                int pc = reader.Position;
                byte op = reader.ReadByte();
                switch (op)
                {
                    case 0x02:
                    case 0x03:
                    case 0x04:
                    {
                        int arity = ReadBlockArity(reader, module);
                        var target = new WasmControlTarget
                        {
                            Opcode = op,
                            StartPc = pc,
                            BodyPc = reader.Position,
                            ElsePc = -1,
                            EndPc = -1,
                            Arity = arity,
                        };
                        map[pc] = target;
                        stack.Push(target);
                        break;
                    }
                    case 0x05:
                    {
                        if (stack.Count == 0 || stack.Peek().Opcode != 0x04)
                        {
                            throw new WasmTrapException("unmatched else opcode in wasm");
                        }

                        WasmControlTarget ifTarget = stack.Peek();
                        ifTarget.ElsePc = reader.Position;
                        map[pc] = ifTarget;
                        break;
                    }
                    case 0x0B:
                    {
                        if (stack.Count > 0)
                        {
                            WasmControlTarget target = stack.Pop();
                            target.EndPc = reader.Position;
                            map[pc] = target;
                        }

                        break;
                    }
                    case 0x0C:
                    case 0x0D:
                    case 0x10:
                    case 0x20:
                    case 0x21:
                    case 0x22:
                    case 0x23:
                    case 0x24:
                    case 0x3F:
                    case 0x40:
                        reader.ReadU32();
                        break;
                    case 0x0E:
                    {
                        int count = ReadBoundedCount(reader, 16384);
                        for (int i = 0; i <= count; i++)
                        {
                            reader.ReadU32();
                        }

                        break;
                    }
                    case 0x11:
                        reader.ReadU32();
                        reader.ReadU32();
                        break;
                    case 0x28:
                    case 0x29:
                    case 0x2A:
                    case 0x2B:
                    case 0x2C:
                    case 0x2D:
                    case 0x2E:
                    case 0x2F:
                    case 0x30:
                    case 0x31:
                    case 0x32:
                    case 0x33:
                    case 0x34:
                    case 0x35:
                    case 0x36:
                    case 0x37:
                    case 0x38:
                    case 0x39:
                    case 0x3A:
                    case 0x3B:
                    case 0x3C:
                    case 0x3D:
                    case 0x3E:
                        reader.ReadU32();
                        reader.ReadU32();
                        break;
                    case 0x41:
                        reader.ReadI32();
                        break;
                    case 0x42:
                        reader.ReadI64();
                        break;
                    case 0x43:
                        reader.ReadBytes(4);
                        break;
                    case 0x44:
                        reader.ReadBytes(8);
                        break;
                    case 0xFC:
                        reader.ReadU32();
                        break;
                    default:
                        break;
                }
            }

            if (stack.Count != 0)
            {
                throw new WasmTrapException("unclosed control block in wasm");
            }

            return map;
        }

        private static int ReadBlockArity(WasmBinaryReader reader, WasmModule module)
        {
            byte first = reader.ReadByte();
            if (first == 0x40)
            {
                return 0;
            }

            if (first == 0x7F || first == 0x7E || first == 0x7D || first == 0x7C)
            {
                return 1;
            }

            reader.Position--;
            int typeIndex = reader.ReadI32();
            if (typeIndex < 0 || typeIndex >= module.Types.Length)
            {
                throw new WasmTrapException("invalid block type index in wasm");
            }

            return module.Types[typeIndex].Results.Length;
        }

        private static int ReadBoundedCount(WasmBinaryReader reader, int max)
        {
            uint count = reader.ReadU32();
            if (count > (uint)max)
            {
                throw new WasmTrapException("wasm section item count exceeds limit");
            }

            return (int)count;
        }
    }
}
