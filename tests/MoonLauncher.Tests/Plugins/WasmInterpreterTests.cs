using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Plugins.L1.Wasm;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WasmInterpreterTests
    {
        private static string FindSampleWasmPath()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, "plugins", "l1-widget-template", "package", "SampleWidget.wasm");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = dir.Parent;
            }

            throw new FileNotFoundException("SampleWidget.wasm not found");
        }

        private static byte[] Section(byte id, params byte[] payload)
        {
            var list = new List<byte> { id };
            WriteUleb(list, (uint)payload.Length);
            list.AddRange(payload);
            return list.ToArray();
        }

        private static void WriteUleb(List<byte> output, uint value)
        {
            do
            {
                byte b = (byte)(value & 0x7F);
                value >>= 7;
                if (value != 0)
                {
                    b |= 0x80;
                }

                output.Add(b);
            }
            while (value != 0);
        }

        private static byte[] BuildSingleFuncModule(byte[] paramTypes, byte[] resultTypes, byte[] locals, byte[] body, int? memMin = null, int? memMax = null)
        {
            var wasm = new List<byte> { 0x00, 0x61, 0x73, 0x6D, 0x01, 0x00, 0x00, 0x00 };

            var typeSec = new List<byte> { 0x01, 0x60 };
            WriteUleb(typeSec, (uint)paramTypes.Length);
            typeSec.AddRange(paramTypes);
            WriteUleb(typeSec, (uint)resultTypes.Length);
            typeSec.AddRange(resultTypes);
            wasm.AddRange(Section(1, typeSec.ToArray()));

            wasm.AddRange(Section(3, new byte[] { 0x01, 0x00 }));

            if (memMin.HasValue)
            {
                var memSec = new List<byte> { 0x01 };
                if (memMax.HasValue)
                {
                    memSec.Add(0x01);
                    WriteUleb(memSec, (uint)memMin.Value);
                    WriteUleb(memSec, (uint)memMax.Value);
                }
                else
                {
                    memSec.Add(0x00);
                    WriteUleb(memSec, (uint)memMin.Value);
                }

                wasm.AddRange(Section(5, memSec.ToArray()));
            }

            var exportSec = new List<byte> { 0x01, 0x02, (byte)'f', (byte)'n', 0x00, 0x00 };
            wasm.AddRange(Section(7, exportSec.ToArray()));

            var fnBody = new List<byte>();
            fnBody.AddRange(locals);
            fnBody.AddRange(body);
            fnBody.Add(0x0B);

            var codeSec = new List<byte> { 0x01 };
            WriteUleb(codeSec, (uint)fnBody.Count);
            codeSec.AddRange(fnBody);
            wasm.AddRange(Section(10, codeSec.ToArray()));

            return wasm.ToArray();
        }

        [Fact]
        public void Parse_RejectsInvalidMagic()
        {
            Assert.Throws<WasmTrapException>(() => WasmModule.Parse(new byte[] { 1, 2, 3, 4, 1, 0, 0, 0 }));
        }

        [Fact]
        public void Invoke_AddAndLoopSum()
        {
            byte[] addModule = BuildSingleFuncModule(
                new byte[] { 0x7F, 0x7F },
                new byte[] { 0x7F },
                new byte[] { 0x00 },
                new byte[] { 0x20, 0x00, 0x20, 0x01, 0x6A });
            var interpAdd = new WasmInterpreter(WasmModule.Parse(addModule));
            WasmVal[] addResult = interpAdd.Invoke("fn", WasmVal.FromI32(19), WasmVal.FromI32(23));
            Assert.Single(addResult);
            Assert.Equal(42, addResult[0].I32);

            byte[] sumLoop = BuildSingleFuncModule(
                new byte[] { 0x7F },
                new byte[] { 0x7F },
                new byte[] { 0x01, 0x02, 0x7F },
                new byte[]
                {
                    0x02, 0x40,
                    0x03, 0x40,
                    0x20, 0x01, 0x20, 0x00, 0x4A, 0x0D, 0x01,
                    0x20, 0x02, 0x20, 0x01, 0x6A, 0x21, 0x02,
                    0x20, 0x01, 0x41, 0x01, 0x6A, 0x21, 0x01,
                    0x0C, 0x00,
                    0x0B,
                    0x0B,
                    0x20, 0x02,
                });
            var interpSum = new WasmInterpreter(WasmModule.Parse(sumLoop));
            WasmVal[] sumResult = interpSum.Invoke("fn", WasmVal.FromI32(10));
            Assert.Equal(55, sumResult[0].I32);
        }

        [Fact]
        public void Invoke_InfiniteLoopExhaustsFuel()
        {
            byte[] loopModule = BuildSingleFuncModule(
                new byte[0],
                new byte[0],
                new byte[] { 0x00 },
                new byte[] { 0x03, 0x40, 0x0C, 0x00, 0x0B });
            var limits = new WasmLimits { FuelPerInvocation = 500 };
            var interp = new WasmInterpreter(WasmModule.Parse(loopModule), null, limits);
            Assert.Throws<WasmTrapException>(() => interp.Invoke("fn"));
        }

        [Fact]
        public void Invoke_OutOfBoundsMemoryTraps()
        {
            byte[] oobModule = BuildSingleFuncModule(
                new byte[0],
                new byte[] { 0x7F },
                new byte[] { 0x00 },
                new byte[] { 0x41, 0x80, 0x80, 0x08, 0x28, 0x02, 0x00 },
                memMin: 1,
                memMax: 1);
            var interp = new WasmInterpreter(WasmModule.Parse(oobModule));
            Assert.Throws<WasmTrapException>(() => interp.Invoke("fn"));
        }

        [Fact]
        public void Invoke_MemoryGrowRespectsMaxPages()
        {
            byte[] growModule = BuildSingleFuncModule(
                new byte[] { 0x7F },
                new byte[] { 0x7F },
                new byte[] { 0x00 },
                new byte[] { 0x20, 0x00, 0x40, 0x00 },
                memMin: 1,
                memMax: 2);
            var interp = new WasmInterpreter(WasmModule.Parse(growModule));
            Assert.Equal(1, interp.Invoke("fn", WasmVal.FromI32(1))[0].I32);
            Assert.Equal(-1, interp.Invoke("fn", WasmVal.FromI32(1))[0].I32);
        }

        [Fact]
        public void SampleWasmWidget_RunsLifecycleAndUploadsNormalMap()
        {
            byte[] wasm = File.ReadAllBytes(FindSampleWasmPath());
            var calls = new List<string>();
            var runtime = new WasmPluginRuntime(wasm, (method, argsJson) =>
            {
                calls.Add(method);
                if (method == "host.state.get")
                {
                    return "{\"theme\":\"light\"}";
                }

                if (method == "host.command.run")
                {
                    return "{\"ok\":true}";
                }

                return "null";
            });

            Assert.True(runtime.Initialize("{}"));
            IList<WidgetNormalMapAsset> dirty = runtime.DrainDirtyAssets();
            Assert.Single(dirty);
            Assert.Equal("lens", dirty[0].Id);
            Assert.Equal(32, dirty[0].Width);
            Assert.Equal(32, dirty[0].Height);
            Assert.Equal(32 * 32 * 4, dirty[0].RgbaBytes.Length);
            Assert.Empty(runtime.DrainDirtyAssets());

            string listJson = runtime.InvokeJson("widget.list", "{}");
            Assert.Contains("glass-control", listJson);

            string renderJson = runtime.InvokeJson("widget.render", "{\"widgetId\":\"glass-control\"}");
            Assert.Contains("specularRim", renderJson);
            Assert.Contains("emitEvent", renderJson);
            Assert.Contains("host.state.get", calls);

            string eventJson = runtime.InvokeJson("widget.event", "{\"eventId\":\"toggle-theme\"}");
            Assert.Contains("Theme toggled via WASM", eventJson);
            Assert.Contains("host.command.run", calls);

            string invokeJson = runtime.InvokeJson("widget.invoke", "{}");
            Assert.Contains("wasm", invokeJson);

            runtime.Shutdown();
        }
    }
}
