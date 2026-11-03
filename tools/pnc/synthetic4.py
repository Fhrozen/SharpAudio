"""Build a small charsmap blob with the layout the C# reader implements and check that the
real C++ normalizer decodes it identically. Positions are chosen per node so that
node ^ offset(node) ^ label is free for every label, and check(child) == parent follows.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/synthetic4.py
"""

import base64
import struct

import sentencepiece as spm

RULES = {"a": "A", "z": "Z", "ab": "XY", "cd": "", "é": "e", " ": " "}

values = sorted(set(v for v in RULES.values() if v is not None))
block = b"".join(v.encode() + b"\x00" for v in values)
pos = {v: block.index(v.encode()) for v in values}

SIZE = 4096
node_of = {b"": 0}
kids = {}
value_of = {}

for key in sorted(RULES):
    kb = key.encode()
    node = 0
    for i in range(len(kb)):
        path = kb[:i + 1]
        if path not in node_of:
            node_of[path] = len(node_of)
            kids.setdefault(node, []).append((kb[i], node_of[path]))
        node = node_of[path]
    value_of[node] = RULES[key]

nodes = sorted(node_of.values())
offset = {}
taken = set()

for node in nodes:
    labels = [b for b, _ in kids.get(node, [])]
    if node in value_of:
        labels.append(0)
    for o in range(1, 1 << 20):
        slots = {node ^ o ^ c for c in labels}
        if any(s >= SIZE or s in taken for s in slots):
            continue
        offset[node] = o
        taken.update(slots)
        break

units = [0] * SIZE
for node in nodes:
    o = offset[node]
    units[node] = (o << 10) | (1 << 8 if node in value_of else 0)

for node in nodes:
    o = offset[node]
    for c, child in kids.get(node, []):
        p = node ^ o ^ c
        units[p] = ((p ^ node) << 10) | c

for node, val in value_of.items():
    o = offset[node]
    leaf = node ^ o
    units[leaf] = (1 << 31) | (0x7FFFFFFF if val is None else pos[val])

blob = struct.pack("<I", SIZE * 4) + b"".join(struct.pack("<I", u) for u in units) + block
print("blob bytes:", len(blob), "units:", SIZE)


def varint(n):
    out = bytearray()
    while True:
        b = n & 0x7F
        n >>= 7
        if n:
            out.append(b | 0x80)
        else:
            out.append(b)
            return bytes(out)


piece = b"\x0a\x04<unk>" + b"\x15\x00\x00\x00\x00" + b"\x18\x02"
proto = b"\x0a" + varint(len(piece)) + piece + b"\x12" + varint(len(blob)) + blob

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
