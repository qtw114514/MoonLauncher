# MoonLauncher

> A Minecraft launcher. Windows gets a WPF build that is small and needs no runtime installed; macOS and Linux get an Avalonia build.

[简体中文](../README.md) · English

## Download

Builds are published on the [Releases](https://github.com/qtw114514/MoonLauncher/releases) page. Pick the file for your system:

| System | File | Notes |
|---|---|---|
| Windows | `MoonLauncher-windows-x64-wpf.exe` | Single file, double-click to run, no .NET required |
| Windows | `MoonLauncher-windows-x64-avalonia.zip` | Extract and run, requires .NET 8 Desktop Runtime |
| macOS | `MoonLauncher-macos-arm64-avalonia.zip` | Apple Silicon, extract and open `MoonLauncher.app` |
| macOS | `MoonLauncher-macos-x64-avalonia.zip` | Intel, extract and open `MoonLauncher.app` |
| Linux | `MoonLauncher-linux-x64-avalonia.tar.gz` | Extract and run, requires .NET 8 Desktop Runtime |

The macOS build is blocked by Gatekeeper on first launch. Allow it once under System Settings → Privacy & Security.

The Avalonia builds for macOS and Linux require the .NET 8 Desktop Runtime, available from [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/8.0).

## Build from source

Requires the .NET SDK 8.

Windows:

```powershell
./build.ps1
```

macOS and Linux:

```bash
./tools/build.sh
```

Output goes to `dist/`. To build a single target, pass its name, for example `./tools/build.sh macos-arm64-avalonia`.

The WPF build runs on Windows only. Other systems can compile it but cannot start it.

## License

GNU General Public License v3.0. See [LICENSE](../LICENSE) for the full text.
