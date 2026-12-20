#nullable enable
using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.PluginHost;

internal sealed class HostPluginContext : IPluginContext
{
    private readonly HostHttpProxy _httpProxy;
    private readonly CancellationToken _cancellationToken;

    public HostPluginContext(string pluginId, string pluginDirectory, HostHttpProxy httpProxy, CancellationToken cancellationToken)
    {
        PluginId = pluginId;
        PluginDirectory = pluginDirectory;
        _httpProxy = httpProxy;
        _cancellationToken = cancellationToken;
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

        JsonObject result = await _httpProxy.SendAsync(parameters, _cancellationToken).ConfigureAwait(false);
        return result.ToJsonString();
    }
}
