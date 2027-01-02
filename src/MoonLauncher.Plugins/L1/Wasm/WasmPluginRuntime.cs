using System;
using System.Collections.Generic;
using System.Text;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.Plugins.L1.Wasm
{
    public sealed class WasmPluginRuntime
    {
        public const int MaxNormalMapDimension = 256;
        public const int MaxNormalMapBytes = 256 * 1024;
        public const int MaxAssetsPerPlugin = 8;

        private readonly WasmInterpreter _interpreter;
        private readonly Func<string, string, string> _hostCallHandler;
        private readonly Dictionary<string, WidgetNormalMapAsset> _assets = new Dictionary<string, WidgetNormalMapAsset>(StringComparer.Ordinal);
        private bool _assetsDirty;

        public WasmPluginRuntime(
            byte[] wasmBytes,
            Func<string, string, string> hostCallHandler,
            WasmLimits limits = null)
        {
            _hostCallHandler = hostCallHandler;
            WasmModule module = WasmModule.Parse(wasmBytes);
            _interpreter = new WasmInterpreter(module, ResolveImport, limits);

            if (!_interpreter.HasExport("memory", 2))
            {
                throw new WasmTrapException("wasm plugin must export memory");
            }

            if (!_interpreter.HasExport("ml_alloc", 0))
            {
                throw new WasmTrapException("wasm plugin must export ml_alloc");
            }

            if (!_interpreter.HasExport("ml_invoke", 0))
            {
                throw new WasmTrapException("wasm plugin must export ml_invoke");
            }
        }

        public bool Initialize(string contextJson)
        {
            if (!_interpreter.HasExport("ml_init", 0))
            {
                return true;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(contextJson ?? "{}");
            int ptr = _interpreter.AllocateAndWriteUtf8(contextJson ?? "{}");
            WasmVal[] result = _interpreter.Invoke("ml_init", WasmVal.FromI32(ptr), WasmVal.FromI32(bytes.Length));
            return result.Length == 0 || result[0].I32 == 0;
        }

        public string InvokeJson(string method, string argumentsJson)
        {
            byte[] methodBytes = Encoding.UTF8.GetBytes(method ?? string.Empty);
            byte[] argsBytes = Encoding.UTF8.GetBytes(argumentsJson ?? "{}");
            int methodPtr = _interpreter.AllocateAndWriteUtf8(method ?? string.Empty);
            int argsPtr = _interpreter.AllocateAndWriteUtf8(argumentsJson ?? "{}");
            WasmVal[] result = _interpreter.Invoke(
                "ml_invoke",
                WasmVal.FromI32(methodPtr),
                WasmVal.FromI32(methodBytes.Length),
                WasmVal.FromI32(argsPtr),
                WasmVal.FromI32(argsBytes.Length));
            if (result.Length == 0)
            {
                return "null";
            }

            long packed = result[0].I64;
            int outPtr = unchecked((int)(packed >> 32));
            int outLen = unchecked((int)(packed & 0xFFFFFFFFL));
            if (outLen <= 0)
            {
                return "null";
            }

            if (outLen > 512 * 1024)
            {
                throw new WasmTrapException("wasm invoke result exceeds 512 KiB");
            }

            return _interpreter.ReadUtf8(outPtr, outLen);
        }

        public void Shutdown()
        {
            if (_interpreter.HasExport("ml_shutdown", 0))
            {
                _interpreter.Invoke("ml_shutdown");
            }
        }

        public IList<WidgetNormalMapAsset> DrainDirtyAssets()
        {
            if (!_assetsDirty)
            {
                return new List<WidgetNormalMapAsset>();
            }

            _assetsDirty = false;
            return new List<WidgetNormalMapAsset>(_assets.Values);
        }

        public IList<WidgetNormalMapAsset> GetAllAssets()
        {
            return new List<WidgetNormalMapAsset>(_assets.Values);
        }

        private WasmHostFunction ResolveImport(string module, string name)
        {
            if (!string.Equals(module, "moon", StringComparison.Ordinal)
                && !string.Equals(module, "env", StringComparison.Ordinal))
            {
                return null;
            }

            if (string.Equals(name, "host_call", StringComparison.Ordinal))
            {
                return HandleHostCall;
            }

            if (string.Equals(name, "host_set_asset", StringComparison.Ordinal))
            {
                return HandleHostSetAsset;
            }

            return null;
        }

        private WasmVal[] HandleHostCall(WasmInterpreter instance, WasmVal[] args)
        {
            if (args.Length != 4)
            {
                throw new WasmTrapException("host_call expects 4 i32 arguments");
            }

            string method = instance.ReadUtf8(args[0].I32, args[1].I32);
            string argumentsJson = instance.ReadUtf8(args[2].I32, args[3].I32);
            string response = _hostCallHandler == null
                ? "null"
                : (_hostCallHandler(method, argumentsJson) ?? "null");
            byte[] responseBytes = Encoding.UTF8.GetBytes(response);
            int outPtr = instance.AllocateAndWriteUtf8(response);
            long packed = ((long)unchecked((uint)outPtr) << 32) | unchecked((uint)responseBytes.Length);
            return new[] { WasmVal.FromI64(packed) };
        }

        private WasmVal[] HandleHostSetAsset(WasmInterpreter instance, WasmVal[] args)
        {
            if (args.Length != 6)
            {
                throw new WasmTrapException("host_set_asset expects 6 i32 arguments");
            }

            string id = instance.ReadUtf8(args[0].I32, args[1].I32);
            int dataPtr = args[2].I32;
            int dataLen = args[3].I32;
            int width = args[4].I32;
            int height = args[5].I32;
            if (string.IsNullOrEmpty(id)
                || width <= 0 || width > MaxNormalMapDimension
                || height <= 0 || height > MaxNormalMapDimension
                || dataLen != width * height * 4
                || dataLen > MaxNormalMapBytes)
            {
                return new[] { WasmVal.FromI32(-1) };
            }

            if (!_assets.ContainsKey(id) && _assets.Count >= MaxAssetsPerPlugin)
            {
                return new[] { WasmVal.FromI32(-2) };
            }

            byte[] rgba = instance.ReadBytes(dataPtr, dataLen);
            _assets[id] = new WidgetNormalMapAsset
            {
                Id = id,
                Width = width,
                Height = height,
                RgbaBytes = rgba,
            };
            _assetsDirty = true;
            return new[] { WasmVal.FromI32(0) };
        }
    }
}
