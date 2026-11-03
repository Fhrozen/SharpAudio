"""Build a small charsmap blob with the layout the C# reader implements and check that the
real C++ normalizer decodes it identically (round-trip through load_from_serialized_proto).

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/synthetic_blob.py
"""

import base64
import struct

import sentencepiece as spm

# key (UTF-8 bytes) -> replacement (UTF-8 string); None = whitespace flag
RULES = {
    "a": "A",
    "z": "Z",
    "ab": "XY",
    "cd": "",
    "é": "e",
    " ": " ",
}

# normalized block: unique replacements, null-terminated
values = sorted(set(v for v in RULES.values() if v is not None))
block = b"".join(v.encode() + b"\x00" for v in values)
pos = {v: block.index(v.encode()) for v in values}

# double-array: give each node a block of 256 slots for its children
SIZE = 2048
units = [0] * SIZE
node_of = {b'': 0}


children = {}
for key in sorted(RULES):
    node = root
    kb = key.encode()
    for i, b in enumerate(kb):
        path = kb[:i + 1]
        if path not in node_of:
            node_of[path] = len(node_of)
            children.setdefault(node, []).append((b, node_of[path]))
        node = node_of[path]

# assign offsets: node's children live at base = node ^ offset
assigned = {}
used = set()
for node, kids in children.items():
    for b in range(1, 256):
        base = node ^ b
        if base in used or base >= len(units):
            continue
        used.add(base)
        assigned[node] = base
        break

for node, kids in children.items():
    base = assigned[node]
    for b, child in kids:
        units[base + b] = node

# leaves: has_leaf bit on the node, value unit at node ^ offset(node)
for key, val in RULES.items():
    node = node_of[key.encode()]
    base = assigned[node]
    units[node] |= 1 << 8          # has_leaf on the node unit
    units[base] = (1 << 31) | (0x7FFFFFFF if val is None else pos[val])

blob = struct.pack("<I", SIZE * 4) + b"".join(struct.pack("<I", u) for u in units) + block
print("blob bytes:", len(blob), "units:", SIZE)

proto = b"\x0a\x08identity\x12" + bytes([len(blob)]) + blob + b"\x28\x01\x30\x01"
norm = spm.SentencePieceNormalizer()
norm.load_from_serialized_proto(proto)
for key, val in RULES.items():
    got = norm.normalize("x" + key + "y")[2:-1]
    want = "▁" if val is None else val
    print(f"{key!r} -> {got!r} {'OK' if got == want else 'FAIL'}")

print('base64 blob:')
print(base64.b64encode(blob).decode())
