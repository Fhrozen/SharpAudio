"""Build a small charsmap blob with the layout the C# reader implements and check that the
real C++ normalizer decodes it identically (round-trip through load_from_serialized_proto).

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/synthetic2.py
"""

import base64
import struct

import sentencepiece as spm

RULES = {"a": "A", "z": "Z", "ab": "XY", "cd": "", "é": "e", " ": " "}

values = sorted(set(v for v in RULES.values() if v is not None))
block = b"".join(v.encode() + b"\x00" for v in values)
pos = {v: block.index(v.encode()) for v in values}

SIZE = 2048
units = [0] * SIZE
node_of = {b"": 0}
children = {}

for key in sorted(RULES):
    kb = key.encode()
    node = 0
    for i in range(len(kb)):
        path = kb[:i + 1]
        if path not in node_of:
            node_of[path] = len(node_of)
            children.setdefault(node, []).append((kb[i], node_of[path]))
        node = node_of[path]

used = {0}
assigned = {}
for node, kids in children.items():
    for c in range(1, 256):
        base = node ^ c
        if base in used or base >= SIZE:
            continue
        if any(base + b >= SIZE or (base + b) in used for b, _ in kids):
            continue
        assigned[node] = base
        used.update(base + b for b, _ in kids)
        break

for node, kids in children.items():
    base = assigned[node]
    for b, child in kids:
        units[base + b] = node

for key, val in RULES.items():
    node = node_of[key.encode()]
    base = assigned[node]
    units[node] |= 1 << 8
    units[base] = (1 << 31) | (0x7FFFFFFF if val is None else pos[val])

blob = struct.pack("<I", SIZE * 4) + b"".join(struct.pack("<I", u) for u in units) + block
print("blob bytes:", len(blob), "units:", SIZE)

proto = b"\x0a\x08identity\x12" + bytes([len(blob)]) + blob + b"\x28\x01\x30\x01"
norm = spm.SentencePieceNormalizer()
norm.load_from_serialized_proto(proto)

ok = 0
for key, val in sorted(RULES.items()):
    got = norm.normalize("x" + key + "y")[2:-1]
    want = "▁" if val is None else val
    ok += got == want
    print(f"{key!r} -> {got!r} {'OK' if got == want else 'FAIL'}")
print(f"round-trip: {ok}/{len(RULES)}")

print("\nbase64 blob:")
print(base64.b64encode(blob).decode())
