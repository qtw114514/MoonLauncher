using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.L1
{
    public sealed class PluginManager : IDisposable
    {
        private readonly PluginHostOptions _options;
        private readonly L1TrustPolicy _trust;
        private readonly Dictionary<string, L1PluginProcess> _plugins = new Dictionary<string, L1PluginProcess>(StringComparer.Ordinal);
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private bool _disposed;

        public PluginManager(PluginHostOptions options, L1TrustPolicy trust)
        {
            _options = options ?? throw new ArgumentNullException("options");
            _trust = trust ?? throw new ArgumentNullException("trust");
        }

        public int ActiveCount
        {
            get { return _plugins.Count; }
        }

        public async Task<L1PluginManifest> LoadAsync(string manifestPath, bool unsignedPluginsEnabled, CancellationToken cancellationToken)
        {
            if (manifestPath == null)
            {
                throw new ArgumentNullException("manifestPath");
            }

            if (new FileInfo(manifestPath).Length > ManifestJson.MaximumBytes)
            {
                throw new PluginManifestException("manifest exceeds 1 MiB");
            }

            L1PluginManifest manifest = L1ManifestParser.Parse(File.ReadAllText(manifestPath));
            string directory = Path.GetDirectoryName(Path.GetFullPath(manifestPath));
            string assemblyPath = Path.GetFullPath(Path.Combine(directory, manifest.Entry));
            if (!string.Equals(Path.GetDirectoryName(assemblyPath), directory, StringComparison.Ordinal)
                || !File.Exists(assemblyPath))
            {
                throw new PluginTrustException("plugin assembly is missing or outside its manifest directory");
            }

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposed();
                if (_plugins.ContainsKey(manifest.Id))
                {
                    throw new InvalidOperationException("plugin is already loaded: " + manifest.Id);
                }

                _trust.Authorize(manifest, assemblyPath, unsignedPluginsEnabled);
                var process = new L1PluginProcess(manifest, assemblyPath, _options);
                try
                {
                    await process.StartAsync(cancellationToken).ConfigureAwait(false);
                    _plugins.Add(manifest.Id, process);
                    return manifest;
                }
                catch
                {
                    process.Dispose();
                    throw;
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<string> InvokeAsync(string pluginId, string method, string argumentsJson, CancellationToken cancellationToken)
        {
            L1PluginProcess process;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposed();
                if (!_plugins.TryGetValue(pluginId, out process))
                {
                    throw new KeyNotFoundException("L1 plugin was not found: " + pluginId);
                }
            }
            finally
            {
                _gate.Release();
            }

            return await process.InvokeAsync(method, argumentsJson, cancellationToken).ConfigureAwait(false);
        }

        public async Task UnloadAsync(string pluginId, CancellationToken cancellationToken)
        {
            L1PluginProcess process;
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!_plugins.TryGetValue(pluginId, out process))
                {
                    return;
                }

                _plugins.Remove(pluginId);
            }
            finally
            {
                _gate.Release();
            }

            process.Stop();
            process.Dispose();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (L1PluginProcess process in _plugins.Values)
            {
                process.Dispose();
            }

            _plugins.Clear();
            _gate.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("PluginManager");
            }
        }
    }
}
