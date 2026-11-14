# MoonLauncher

> Minecraft 启动器。Windows 提供 WPF 版，体积小、无需安装运行时；macOS 与 Linux 提供 Avalonia 版。

简体中文 · [English](docs/README_en.md)

## 下载

产物发布在 [Releases](https://github.com/qtw114514/MoonLauncher/releases) 页面，按你的系统选择：

| 系统 | 文件 | 说明 |
|---|---|---|
| Windows | `MoonLauncher-windows-x64-wpf.exe` | 单文件，双击即用，无需安装 .NET |
| Windows | `MoonLauncher-windows-x64-avalonia.zip` | 解压后运行，需 .NET 8 桌面运行时 |
| macOS | `MoonLauncher-macos-arm64-avalonia.zip` | Apple 芯片，解压后打开 `MoonLauncher.app` |
| macOS | `MoonLauncher-macos-x64-avalonia.zip` | Intel 芯片，解压后打开 `MoonLauncher.app` |
| Linux | `MoonLauncher-linux-x64-avalonia.tar.gz` | 解压后运行，需 .NET 8 桌面运行时 |

macOS 版首次打开会被 Gatekeeper 拦截，在「系统设置 → 隐私与安全性」中允许一次即可。

macOS 与 Linux 的 Avalonia 版需要 .NET 8 桌面运行时，可从 [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/8.0) 获取。

## 从源码构建

需要 .NET SDK 8。

Windows：

```powershell
./build.ps1
```

macOS 与 Linux：

```bash
./tools/build.sh
```

产物输出到 `dist/`。只构建某一个平台时，传入目标名，例如 `./tools/build.sh macos-arm64-avalonia`。

WPF 版只能在 Windows 上运行。其他系统可以编译它，但无法启动。

## 许可证

GNU General Public License v3.0，全文见 [LICENSE](LICENSE)。
