#!/usr/bin/env python3
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

KEY = re.compile(r'x:Key="([^"]+)"')
REFERENCE = re.compile(r"\{(?:StaticResource|DynamicResource)\s+([^\s},]+)\s*[},]")


def main() -> int:
    files = sorted(list((ROOT / "src").rglob("*.xaml")) + list((ROOT / "src").rglob("*.axaml")))
    if not files:
        print("未找到 XAML 文件", file=sys.stderr)
        return 1

    defined = set()
    references = {}

    for path in files:
        text = path.read_text(encoding="utf-8")
        defined.update(KEY.findall(text))
        for name in REFERENCE.findall(text):
            references.setdefault(name, []).append(path)

    missing = []
    for name, paths in sorted(references.items()):
        if "." in name:
            continue
        if name not in defined:
            for path in paths:
                missing.append(f"{path.relative_to(ROOT)}: {name}")

    if missing:
        print("存在未定义的 XAML 资源键:", file=sys.stderr)
        for line in missing:
            print("  " + line, file=sys.stderr)
        return 1

    print(f"XAML 资源键检查通过：{len(files)} 个文件，{len(defined)} 个定义，{len(references)} 个引用")
    return 0


if __name__ == "__main__":
    sys.exit(main())
