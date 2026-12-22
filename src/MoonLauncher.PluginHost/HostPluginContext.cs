#nullable enable
using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.PluginHost;

internal sealed class HostPluginContext : IPluginContext
{
    private readonly CancellationToken _cancellationToken;
    private readonly Func<string, string, CancellationToken, Task<string>>? _httpHandler;

    public HostPluginContext(string pluginId, string pluginDirectory, HostHttpProxy httpProxy, CancellationToken cancellationToken)
        : this(pluginId, pluginDirectory, httpProxy, cancellationToken, null)
    {
    }

    public HostPluginContext(string pluginId, string pluginDirectory, HostHttpProxy? httpProxy,
        CancellationToken cancellationToken, Func<string, string, CancellationToken, Task<string>>? httpHandler)
    {
        PluginId = pluginId;
        PluginDirectory = pluginDirectory;
        _cancellationToken = cancellationToken;
        _httpHandler = httpHandler;
    }

    public string PluginId { get; }

    public string PluginDirectory { get; }

    public async Task<string> InvokeHostAsync(string method, string argumentsJson)
    {
        if (method != "host.http")
        {
            throw new InvalidOperationException("unknown host method: " + method);
        }

        JsonObject? parameters = JsonNode.Parse(argumentsJson) as JsonObject;
        if (parameters == null)
        {
            throw new ArgumentException("host.http arguments must be a JSON object", "argumentsJson");
        }

        if (_httpHandler == null)
        {
            throw new InvalidOperationException("host.http reverse channel is not available");
        }

        return await _httpHandler(method, argumentsJson, _cancellationToken).ConfigureAwait(false);
    }
}

