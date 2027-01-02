import json
import math
import os
import struct


def uleb(n):
    out = bytearray()
    while True:
        b = n & 0x7F
        n >>= 7
        if n:
            out.append(b | 0x80)
        else:
            out.append(b)
            return bytes(out)


def sleb(n):
    out = bytearray()
    while True:
        b = n & 0x7F
        n >>= 7
        if (n == 0 and (b & 0x40) == 0) or (n == -1 and (b & 0x40) != 0):
            out.append(b)
            return bytes(out)
        out.append(b | 0x80)


def vec(items):
    return uleb(len(items)) + b"".join(items)


def name(s):
    raw = s.encode("utf-8")
    return uleb(len(raw)) + raw


def section(sec_id, payload):
    return bytes([sec_id]) + uleb(len(payload)) + payload


def functype(params, results):
    return b"\x60" + vec([bytes([p]) for p in params]) + vec([bytes([r]) for r in results])


def i32_const(v):
    return b"\x41" + sleb(v)


def i64_const(v):
    return b"\x42" + sleb(v)


def local_get(i):
    return b"\x20" + uleb(i)


def local_set(i):
    return b"\x21" + uleb(i)


def global_get(i):
    return b"\x23" + uleb(i)


def global_set(i):
    return b"\x24" + uleb(i)


def call_fn(i):
    return b"\x10" + uleb(i)


def pack_ptr_len(ptr, length):
    val = ((ptr & 0xFFFFFFFF) << 32) | (length & 0xFFFFFFFF)
    if val >= (1 << 63):
        val -= 1 << 64
    return i64_const(val)


def make_normal_map(size):
    buf = bytearray(size * size * 4)
    half = (size - 1) / 2.0
    bevel = size * 0.28
    for y in range(size):
        for x in range(size):
            dx = (x - half) / half
            dy = (y - half) / half
            edge = min(x, y, size - 1 - x, size - 1 - y)
            if edge < bevel:
                t = 1.0 - (edge / bevel)
                dist = math.sqrt(dx * dx + dy * dy) + 1e-6
                nx = (dx / dist) * t * 0.78
                ny = (dy / dist) * t * 0.78
            else:
                nx = 0.0
                ny = 0.0
            nz = math.sqrt(max(0.05, 1.0 - nx * nx - ny * ny))
            idx = (y * size + x) * 4
            buf[idx + 0] = max(0, min(255, int(round((nx * 0.5 + 0.5) * 255.0))))
            buf[idx + 1] = max(0, min(255, int(round((ny * 0.5 + 0.5) * 255.0))))
            buf[idx + 2] = max(0, min(255, int(round((nz * 0.5 + 0.5) * 255.0))))
            buf[idx + 3] = 255
    return bytes(buf)


def build_wasm():
    normal_size = 32
    normal_rgba = make_normal_map(normal_size)

    widget_list = [
        {
            "id": "glass-control",
            "title": "Liquid Glass",
            "size": "md",
            "sizes": ["sm", "md", "lg"],
            "description": "WASM liquid glass demo widget",
            "slot": "home.right",
        }
    ]

    effect_graph = {
        "nodes": [
            {"type": "backdrop"},
            {"type": "blur", "radius": 14},
            {"type": "displace", "normalMap": "lens", "strength": 18},
            {"type": "chromaticAberration", "offset": 2.0},
            {"type": "specularRim", "lightX": 0.22, "lightY": 0.14, "intensity": 0.85, "sharpness": 3.5},
            {"type": "tint", "color": "#FFFFFF", "opacity": 0.22},
            {"type": "noise", "strength": 0.035},
        ]
    }

    render_layout = {
        "type": "box",
        "padding": "md",
        "effect": effect_graph,
        "child": {
            "type": "stack",
            "direction": "vertical",
            "spacing": "sm",
            "children": [
                {"type": "badge", "text": "WASM L1", "tone": "accent"},
                {"type": "text", "text": "Liquid Glass Surface", "role": "title", "maxLines": 1},
                {"type": "text", "text": "Optical filter graph with normal map refraction", "role": "caption", "maxLines": 2},
                {
                    "type": "stack",
                    "direction": "horizontal",
                    "spacing": "sm",
                    "children": [
                        {
                            "type": "button",
                            "label": "Toggle Theme",
                            "style": "primary",
                            "action": {"type": "emitEvent", "eventId": "toggle-theme", "payload": {"source": "widget"}},
                        },
                        {
                            "type": "button",
                            "label": "Open Settings",
                            "style": "ghost",
                            "action": {"type": "runCommand", "id": "navigation.settings"},
                        },
                    ],
                },
            ],
        },
    }

    event_payload = {
        "layout": {
            "type": "box",
            "padding": "md",
            "effect": {
                "nodes": [
                    {"type": "backdrop"},
                    {"type": "blur", "radius": 16},
                    {"type": "displace", "normalMap": "lens", "strength": 24},
                    {"type": "chromaticAberration", "offset": 3.0},
                    {"type": "specularRim", "lightX": 0.78, "lightY": 0.18, "intensity": 0.95, "sharpness": 4.0},
                    {"type": "tint", "color": "#3B6CE3", "opacity": 0.2},
                    {"type": "noise", "strength": 0.04},
                ]
            },
            "child": {
                "type": "stack",
                "direction": "vertical",
                "spacing": "sm",
                "children": [
                    {"type": "badge", "text": "Event Handled", "tone": "accent"},
                    {"type": "text", "text": "Theme toggled via WASM", "role": "title", "maxLines": 1},
                    {
                        "type": "button",
                        "label": "Toggle Again",
                        "style": "primary",
                        "action": {"type": "emitEvent", "eventId": "toggle-theme", "payload": {"source": "widget"}},
                    },
                ],
            },
        }
    }

    invoke_payload = {"ok": True, "runtime": "wasm"}

    blobs = {}
    cursor = 256

    def add_blob(key, raw):
        nonlocal cursor
        ptr = cursor
        blobs[key] = (ptr, len(raw), raw)
        cursor += (len(raw) + 7) & ~7
        return ptr, len(raw)

    normal_id_ptr, normal_id_len = add_blob("normal_id", b"lens")
    list_ptr, list_len = add_blob("list", json.dumps(widget_list, separators=(",", ":")).encode("utf-8"))
    render_ptr, render_len = add_blob("render", json.dumps({"layout": render_layout}, separators=(",", ":")).encode("utf-8"))
    event_ptr, event_len = add_blob("event", json.dumps(event_payload, separators=(",", ":")).encode("utf-8"))
    invoke_ptr, invoke_len = add_blob("invoke", json.dumps(invoke_payload, separators=(",", ":")).encode("utf-8"))
    m_list_ptr, m_list_len = add_blob("m_list", b"widget.list")
    m_render_ptr, m_render_len = add_blob("m_render", b"widget.render")
    m_event_ptr, m_event_len = add_blob("m_event", b"widget.event")
    h_state_ptr, h_state_len = add_blob("h_state", b"host.state.get")
    h_cmd_ptr, h_cmd_len = add_blob("h_cmd", b"host.command.run")
    args_empty_ptr, args_empty_len = add_blob("args_empty", b"{}")
    args_cmd_ptr, args_cmd_len = add_blob("args_cmd", json.dumps({"id": "theme.toggle"}, separators=(",", ":")).encode("utf-8"))
    normal_ptr = 8192
    heap_base = 16384

    I32 = 0x7F
    I64 = 0x7E
    VOID = 0x40

    types = [
        functype([I32, I32, I32, I32], [I64]),
        functype([I32, I32, I32, I32, I32, I32], [I32]),
        functype([I32, I32, I32, I32], [I32]),
        functype([I32], [I32]),
        functype([I32, I32], [I32]),
        functype([], []),
    ]

    imports = [
        name("moon") + name("host_call") + b"\x00" + uleb(0),
        name("moon") + name("host_set_asset") + b"\x00" + uleb(1),
    ]

    funcs = [uleb(2), uleb(3), uleb(4), uleb(0), uleb(5)]

    mem_sec = vec([b"\x01" + uleb(1) + uleb(4)])
    global_sec = vec([bytes([I32, 1]) + i32_const(heap_base) + b"\x0B"])

    exports = [
        name("memory") + b"\x02" + uleb(0),
        name("ml_alloc") + b"\x00" + uleb(3),
        name("ml_init") + b"\x00" + uleb(4),
        name("ml_invoke") + b"\x00" + uleb(5),
        name("ml_shutdown") + b"\x00" + uleb(6),
    ]

    mem_eq_body = (
        vec([uleb(1) + bytes([I32])])
        + local_get(1)
        + local_get(3)
        + b"\x47"
        + b"\x04" + bytes([VOID])
        + i32_const(0)
        + b"\x0F"
        + b"\x0B"
        + i32_const(0)
        + local_set(4)
        + b"\x02" + bytes([VOID])
        + b"\x03" + bytes([VOID])
        + local_get(4)
        + local_get(1)
        + b"\x4F"
        + b"\x0D" + uleb(1)
        + local_get(0)
        + local_get(4)
        + b"\x6A"
        + b"\x2D\x00\x00"
        + local_get(2)
        + local_get(4)
        + b"\x6A"
        + b"\x2D\x00\x00"
        + b"\x47"
        + b"\x04" + bytes([VOID])
        + i32_const(0)
        + b"\x0F"
        + b"\x0B"
        + local_get(4)
        + i32_const(1)
        + b"\x6A"
        + local_set(4)
        + b"\x0C" + uleb(0)
        + b"\x0B"
        + b"\x0B"
        + i32_const(1)
        + b"\x0B"
    )

    alloc_body = (
        vec([uleb(1) + bytes([I32])])
        + global_get(0)
        + i32_const(3)
        + b"\x6A"
        + i32_const(-4)
        + b"\x71"
        + local_set(1)
        + local_get(1)
        + local_get(0)
        + b"\x6A"
        + global_set(0)
        + local_get(1)
        + b"\x0B"
    )

    init_body = (
        vec([])
        + i32_const(normal_id_ptr)
        + i32_const(normal_id_len)
        + i32_const(normal_ptr)
        + i32_const(len(normal_rgba))
        + i32_const(normal_size)
        + i32_const(normal_size)
        + call_fn(1)
        + b"\x1A"
        + i32_const(0)
        + b"\x0B"
    )

    invoke_body = (
        vec([])
        + local_get(0)
        + local_get(1)
        + i32_const(m_list_ptr)
        + i32_const(m_list_len)
        + call_fn(2)
        + b"\x04" + bytes([VOID])
        + pack_ptr_len(list_ptr, list_len)
        + b"\x0F"
        + b"\x0B"
        + local_get(0)
        + local_get(1)
        + i32_const(m_render_ptr)
        + i32_const(m_render_len)
        + call_fn(2)
        + b"\x04" + bytes([VOID])
        + i32_const(h_state_ptr)
        + i32_const(h_state_len)
        + i32_const(args_empty_ptr)
        + i32_const(args_empty_len)
        + call_fn(0)
        + b"\x1A"
        + pack_ptr_len(render_ptr, render_len)
        + b"\x0F"
        + b"\x0B"
        + local_get(0)
        + local_get(1)
        + i32_const(m_event_ptr)
        + i32_const(m_event_len)
        + call_fn(2)
        + b"\x04" + bytes([VOID])
        + i32_const(h_cmd_ptr)
        + i32_const(h_cmd_len)
        + i32_const(args_cmd_ptr)
        + i32_const(args_cmd_len)
        + call_fn(0)
        + b"\x1A"
        + pack_ptr_len(event_ptr, event_len)
        + b"\x0F"
        + b"\x0B"
        + pack_ptr_len(invoke_ptr, invoke_len)
        + b"\x0B"
    )

    shutdown_body = vec([]) + b"\x0B"

    code_items = [
        uleb(len(mem_eq_body)) + mem_eq_body,
        uleb(len(alloc_body)) + alloc_body,
        uleb(len(init_body)) + init_body,
        uleb(len(invoke_body)) + invoke_body,
        uleb(len(shutdown_body)) + shutdown_body,
    ]

    data_segments = []
    for _, (ptr, _, raw) in blobs.items():
        data_segments.append(b"\x00" + i32_const(ptr) + b"\x0B" + uleb(len(raw)) + raw)
    data_segments.append(b"\x00" + i32_const(normal_ptr) + b"\x0B" + uleb(len(normal_rgba)) + normal_rgba)

    wasm = (
        b"\x00asm\x01\x00\x00\x00"
        + section(1, vec(types))
        + section(2, vec(imports))
        + section(3, vec(funcs))
        + section(5, mem_sec)
        + section(6, global_sec)
        + section(7, vec(exports))
        + section(10, vec(code_items))
        + section(11, vec(data_segments))
    )
    return wasm


if __name__ == "__main__":
    script_dir = os.path.dirname(os.path.abspath(__file__))
    out_path = os.path.join(script_dir, "package", "SampleWidget.wasm")
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    data = build_wasm()
    with open(out_path, "wb") as f:
        f.write(data)
    print(f"wrote {out_path} ({len(data)} bytes)")
