#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.PluginHost;

internal sealed class HostServer
{
    private const int ProtocolVersion = 1;
    private const int CompatibleLauncherMajor = 0;

    private readonly Stream _input;
    private readonly Stream _output;
    private readonly int _announcedProtocol;
    private IPlugin? _plugin;
    private string? _pluginId;
    private HostHttpProxy? _httpProxy;

    public HostServer(Stream input, Stream output, int announcedProtocol)
    {
        _input = input;
        _output = output;
        _announcedProtocol = announcedProtocol;
    }

    public async Task RunAsync()
    {
        while (true)
        {
            byte[]? frame = await HostFrame.ReadAsync(_input);
            if (frame == null)
            {
                return;
            }

            long? id = null;
            try
            {
                JsonObject request = ParseRequest(frame, ref id);
                long requestId = id!.Value;
                string method = request["method"]!.GetValue<string>();
                JsonObject parameters = request["params"]!.AsObject();
                JsonNode? result = await HandleAsync(method, parameters);
                await WriteAsync(new JsonObject
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = requestId,
                    ["result"] = result,
                });

                if (method == "plugin.shutdown")
                {
                    return;
                }
            }
            catch (RpcException ex)
            {
                await WriteErrorAsync(id, ex.Code, ex.Message);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                if (id == null)
                {
                    throw;
                }

                await WriteErrorAsync(id, -32000, ex.Message);
            }
        }
    }

    private async Task<JsonNode?> HandleAsync(string method, JsonObject parameters)
    {
        switch (method)
        {
            case "host.handshake":
                if (_plugin != null || _pluginId != null)
                {
                    throw new RpcException(-32600, "handshake must be the first request");
                }

                Handshake(parameters, _announcedProtocol);
                _pluginId = string.Empty;
                return new JsonObject { ["protocol"] = ProtocolVersion };
            case "plugin.load":
                if (_pluginId == null || _plugin != null)
                {
                    throw new RpcException(-32600, "plugin.load requires one completed handshake");
                }

                await LoadAsync(parameters);
                return new JsonObject { ["loaded"] = true };
            case "plugin.invoke":
                if (_plugin == null)
                {
                    throw new RpcException(-32600, "plugin is not loaded");
                }

                return await InvokeAsync(parameters);
            case "plugin.shutdown":
                if (_plugin != null)
                {
                    Fields(parameters, "params");
                    await _plugin.ShutdownAsync();
                }

                return null;
            default:
                throw new RpcException(-32601, "method not found");
        }
    }

    private static void Handshake(JsonObject parameters, int announcedProtocol)
    {
        Fields(parameters, "params", "protocol", "launcherVersion");
        int protocol = parameters["protocol"]!.GetValue<int>();
        string launcherVersion = parameters["launcherVersion"]!.GetValue<string>();
        string majorText = launcherVersion.Split('.')[0];
        if (!int.TryParse(majorText, out int major))
        {
            throw new RpcException(-32602, "invalid launcher version");
        }

        if (protocol != ProtocolVersion || announcedProtocol != ProtocolVersion || major != CompatibleLauncherMajor)
        {
            throw new RpcException(-32001, "protocol version is incompatible; upgrade MoonLauncher and PluginHost");
        }
    }

    private async Task LoadAsync(JsonObject parameters)
    {
        FieldsWithOptional(parameters, "params", new[] { "assembly", "pluginId" }, new[] { "sha256", "protocol", "domains" });
        string assemblyPath = Path.GetFullPath(parameters["assembly"]!.GetValue<string>());
        string pluginId = parameters["pluginId"]!.GetValue<string>();
        string? expectedSha256 = parameters["sha256"]?.GetValue<string>();
        int protocol = parameters["protocol"]?.GetValue<int>() ?? ProtocolVersion;
        if (protocol != ProtocolVersion)
        {
            throw new RpcException(-32001, "plugin manifest protocol version is incompatible with PluginHost");
        }

        var domains = new List<string>();
        if (parameters["domains"] is JsonArray domainNodes)
        {
            if (domainNodes.Count > 32)
            {
                throw new RpcException(-32602, "too many network permissions");
            }

            foreach (JsonNode? node in domainNodes)
            {
                domains.Add(node!.GetValue<string>());
            }
        }

        if (!File.Exists(assemblyPath) || !string.Equals(Path.GetExtension(assemblyPath), ".dll", StringComparison.OrdinalIgnoreCase))
        {
            throw new RpcException(-32602, "plugin assembly does not exist");
        }

        byte[] assemblyBytes = await File.ReadAllBytesAsync(assemblyPath);
        if (!string.IsNullOrEmpty(expectedSha256))
        {
            string actualSha256 = Convert.ToHexString(SHA256.HashData(assemblyBytes)).ToLowerInvariant();
            if (!string.Equals(actualSha256, expectedSha256.Trim().ToLowerInvariant(), StringComparison.Ordinal))
            {
                throw new RpcException(-32000, "plugin assembly sha256 mismatch");
            }
        }

        string privateDirectory = Path.Combine(Path.GetDirectoryName(assemblyPath)!, "data");
        Directory.CreateDirectory(privateDirectory);
        try
        {
            HostSandbox.Apply(domains, privateDirectory, assemblyPath, 512);
        }
        catch (Exception ex)
        {
            throw new RpcException(-32002, "L1 sandbox initialization failed: " + ex.Message);
        }

        var context = new PluginAssemblyLoadContext(assemblyPath);
        Assembly assembly;
        using (var stream = new MemoryStream(assemblyBytes, writable: false))
        {
            assembly = context.LoadFromStream(stream);
        }

        ValidateReferences(assembly);
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            throw new RpcException(-32000, "plugin types could not be loaded: " + ex.LoaderExceptions[0]?.Message);
        }

        List<Type> implementations = types.Where(type => type is { IsAbstract: false, IsInterface: false }
            && typeof(IPlugin).IsAssignableFrom(type)).ToList();
        if (implementations.Count != 1)
        {
            throw new RpcException(-32000, "plugin must contain exactly one IPlugin implementation");
        }

        object instance = Activator.CreateInstance(implementations[0])
            ?? throw new RpcException(-32000, "plugin constructor returned no instance");
        var plugin = (IPlugin)instance;
        _httpProxy = new HostHttpProxy(domains);
        await plugin.InitializeAsync(new HostPluginContext(pluginId, privateDirectory, _httpProxy, CancellationToken.None));
        _plugin = plugin;
        _pluginId = pluginId;
    }

    private static void ValidateReferences(Assembly assembly)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<Assembly>();
        queue.Enqueue(assembly);
        while (queue.Count > 0)
        {
            Assembly current = queue.Dequeue();
            foreach (AssemblyName reference in current.GetReferencedAssemblies())
            {
                if (reference.Name == null)
                {
                    continue;
                }

                if (reference.Name.StartsWith("MoonLauncher.", StringComparison.Ordinal)
                    && reference.Name != typeof(IPlugin).Assembly.GetName().Name)
                {
                    throw new RpcException(-32000, "plugin references a forbidden host assembly: " + reference.Name);
                }

                if (visited.Add(reference.Name))
                {
                    try
                    {
                        queue.Enqueue(Assembly.Load(reference));
                    }
                    catch
                    {
                    }
                }
            }
        }
    }

    private async Task<JsonNode?> InvokeAsync(JsonObject parameters)
    {
        Fields(parameters, "params", "method", "argumentsJson");
        string method = parameters["method"]!.GetValue<string>();
        string argumentsJson = parameters["argumentsJson"]!.GetValue<string>();
        using (JsonDocument ignored = JsonDocument.Parse(argumentsJson, new JsonDocumentOptions { MaxDepth = 32 }))
        {
        }

        if (method.StartsWith("widget.", StringComparison.Ordinal))
        {
            if (_plugin is not IL1WidgetPlugin widgetPlugin)
            {
                throw new RpcException(-32601, "plugin does not implement IL1WidgetPlugin");
            }

            return await InvokeWidgetAsync(widgetPlugin, method, argumentsJson);
        }

        string result = await _plugin!.InvokeAsync(method, argumentsJson);
        return JsonNode.Parse(result ?? "null", new JsonNodeOptions { });
    }

    private static async Task<JsonNode?> InvokeWidgetAsync(
        IL1WidgetPlugin plugin, string method, string argumentsJson)
    {
        if (method == "widget.list")
        {
            if (JsonNode.Parse(argumentsJson) is not JsonObject listArguments || listArguments.Count != 0)
            {
                throw new RpcException(-32602, "widget.list requires an empty object");
            }

            IList<L1WidgetDefinition> widgets = await plugin.GetWidgetsAsync();
            if (widgets == null || widgets.Count == 0 || widgets.Count > 32)
            {
                throw new RpcException(-32000, "widget.list must return between 1 and 32 widgets");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (L1WidgetDefinition widget in widgets)
            {
                if (widget == null || string.IsNullOrEmpty(widget.Id) || widget.Id.Length > 64
                    || string.IsNullOrEmpty(widget.Title) || widget.Title.Length > 256
                    || (widget.Description?.Length ?? 0) > 1024 || (widget.Icon?.Length ?? 0) > 128
                    || !seen.Add(widget.Id))
                {
                    throw new RpcException(-32000, "widget.list contains an invalid or duplicate widget definition");
                }
            }

            return JsonSerializer.SerializeToNode(widgets, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            });
        }

        if (method != "widget.invoke")
        {
            throw new RpcException(-32601, "widget method not found");
        }

        if (JsonNode.Parse(argumentsJson) is not JsonObject invokeArguments)
        {
            throw new RpcException(-32602, "widget.invoke requires an object");
        }

        Fields(invokeArguments, "widget.invoke", "widgetId", "method", "argumentsJson");
        string widgetId = invokeArguments["widgetId"]!.GetValue<string>();
        string widgetMethod = invokeArguments["method"]!.GetValue<string>();
        string widgetArgumentsJson = invokeArguments["argumentsJson"]!.GetValue<string>();
        using (JsonDocument ignored = JsonDocument.Parse(widgetArgumentsJson))
        {
        }

        string result = await plugin.InvokeWidgetAsync(widgetId, widgetMethod, widgetArgumentsJson);
        return JsonNode.Parse(result ?? "null");
    }

    private static JsonObject ParseRequest(byte[] frame, ref long? id)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(new UTF8Encoding(false, true).GetString(frame))?.AsObject()
                ?? throw new RpcException(-32600, "request must be an object");
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException or InvalidOperationException)
        {
            throw new RpcException(-32700, "invalid JSON request");
        }

        if (root["id"] != null)
        {
            try
            {
                long parsedId = root["id"]!.GetValue<long>();
                if (parsedId > 0)
                {
                    id = parsedId;
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException)
            {
            }
        }

        Fields(root, "request", "jsonrpc", "id", "method", "params");
        if (root["jsonrpc"]!.GetValue<string>() != "2.0"
            || !root["method"]!.GetValue<string>().Any()
            || root["params"] is not JsonObject)
        {
            throw new RpcException(-32600, "invalid JSON-RPC request");
        }

        if (id == null || id.Value <= 0)
        {
            throw new RpcException(-32600, "invalid request id");
        }

        return root;
    }

    private static void Fields(JsonObject value, string path, params string[] required)
    {
        FieldsWithOptional(value, path, required, Array.Empty<string>());
    }

    private static void FieldsWithOptional(JsonObject value, string path, string[] required, string[] optional)
    {
        var allowed = new HashSet<string>(required, StringComparer.Ordinal);
        foreach (string name in optional)
        {
            allowed.Add(name);
        }

        foreach (KeyValuePair<string, JsonNode?> pair in value)
        {
            if (!allowed.Contains(pair.Key))
            {
                throw new RpcException(-32600, path + " contains unknown field " + pair.Key);
            }
        }

        foreach (string name in required)
        {
            if (value[name] == null)
            {
                throw new RpcException(-32602, path + "." + name + " is required");
            }
        }
    }

    private Task WriteErrorAsync(long? id, int code, string message)
    {
        return WriteAsync(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message,
            },
        });
    }

    private Task WriteAsync(JsonObject response)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(response.ToJsonString());
        return HostFrame.WriteAsync(_output, bytes);
    }
}
