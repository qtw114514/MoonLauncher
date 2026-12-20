#nullable enable
using System;
using System.Reflection;
using System.Runtime.Loader;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.PluginHost;

internal sealed class PluginAssemblyLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public PluginAssemblyLoadContext(string assemblyPath)
        : base(isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(assemblyPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name == typeof(IPlugin).Assembly.GetName().Name)
        {
            return null;
        }

        if (assemblyName.Name != null && assemblyName.Name.StartsWith("MoonLauncher.", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("forbidden host assembly reference: " + assemblyName.Name);
        }

        string? path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path == null ? null : LoadFromAssemblyPath(path);
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        string? path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path == null ? nint.Zero : LoadUnmanagedDllFromPath(path);
    }
}
