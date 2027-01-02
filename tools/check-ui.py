#!/usr/bin/env python3
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

KEY = re.compile(r'x:Key="([^"]+)"')
REFERENCE = re.compile(r"\{(?:StaticResource|DynamicResource)\s+([^\s},]+)\s*[},]")
CS_RESOURCE_KEY = re.compile(
    r'(?:AddBrush|AddColor|AddDouble|AddThickness|AddCornerRadius|AddDuration|AddResource|SetIfChanged)\s*\(\s*[^,]+,\s*"([^"]+)"'
    r'|\br\s*\[\s*"([^"]+)"\s*\]\s*='
    r'|\{\s*"((?:Icon|Brush|Color|FontSize|CornerRadius|Thickness|Style|Shadow|Duration)\.[^"]+)"\s*,'
)
FRAMEWORK_PREFIXES = (
    "SystemParameters.",
    "SystemColors.",
    "SystemFonts.",
    "x:Static",
)
FRAMEWORK_KEYS = {
    "BooleanToVisibilityConverter",
    "SystemAccentColor",
}


def scan_project(project_dir: Path, ext: str):
    xaml_files = sorted(project_dir.rglob(f"*{ext}"))
    cs_files = sorted(
        p for p in project_dir.rglob("*.cs")
        if "obj" not in p.parts and "bin" not in p.parts
    )
    defined = set(FRAMEWORK_KEYS)
    references = {}

    for path in xaml_files:
        if "obj" in path.parts or "bin" in path.parts:
            continue
        text = path.read_text(encoding="utf-8")
        defined.update(KEY.findall(text))
        for name in REFERENCE.findall(text):
            references.setdefault(name, []).append(path)

    for path in cs_files:
        text = path.read_text(encoding="utf-8")
        for groups in CS_RESOURCE_KEY.findall(text):
            for key in groups:
                if key:
                    defined.add(key)

    missing = []
    for name, paths in sorted(references.items()):
        if any(name.startswith(prefix) for prefix in FRAMEWORK_PREFIXES):
            continue
        if name not in defined:
            for path in paths:
                missing.append(f"{path.relative_to(ROOT)}: {name}")

    return len(xaml_files), len(defined), len(references), missing


def main() -> int:
    projects = [
        (ROOT / "src" / "MoonLauncher.Wpf", ".xaml"),
        (ROOT / "src" / "MoonLauncher.Avalonia", ".axaml"),
    ]
    total_files = 0
    total_defined = 0
    total_refs = 0
    missing = []

    for project_dir, ext in projects:
        if not project_dir.exists():
            continue
        files_count, def_count, ref_count, proj_missing = scan_project(project_dir, ext)
        total_files += files_count
        total_defined += def_count
        total_refs += ref_count
        missing.extend(proj_missing)

    if total_files == 0:
        print("未找到 XAML 文件", file=sys.stderr)
        return 1

    if missing:
        print("存在未定义的 XAML 资源键:", file=sys.stderr)
        for line in missing:
            print("  " + line, file=sys.stderr)
        return 1

    print(f"XAML 资源键检查通过：{total_files} 个文件，{total_defined} 个定义，{total_refs} 个引用")
    return 0


if __name__ == "__main__":
    sys.exit(main())
