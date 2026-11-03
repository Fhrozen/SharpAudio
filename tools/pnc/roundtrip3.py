import base64, struct
import sentencepiece as spm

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

RULES = {"a": "A", "z": "Z", "ab": "XY", "cd": "", "\u00e9": "e", " ": " "}
values = sorted(set(v for v in RULES.values() if v is not None))
block = b"".join(v.encode() + b"\x00" for v in values)
pos = {v: block.index(v.encode()) for v in values}
SIZE = 4096
units = [0] * SIZE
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
    for c in range(1, 256):
        base = node ^ c
        slots = [base + b for b in labels]
        if any(s >= SIZE or s in taken for s in slots):
            continue
        offset[node] = base
        taken.update(slots)
        break
for node in nodes:
    base = offset[node]
    for b, child in kids.get(node, []):
        units[base + b] = node
    if node in value_of:
        units[node] |= 1 << 8
        units[base] = (1 << 31) | (0x7FFFFFFF if value_of[node] is None else pos[value_of[node]])

blob = struct.pack("<I", SIZE * 4) + b"".join(struct.pack("<I", u) for u in units) + block
name = b"identity"
spec = b"\x0a" + varint(len(name)) + name + b"\x12" + varint(len(blob)) + blob + b"\x20\x01\x28\x01"
piece = b"\x0a" + varint(4) + b"<unk>" + b"\x15\x00\x00\x00\x00" + b"\x18\x02"
model = b"\x0a" + varint(len(piece)) + piece + b"\x12" + varint(len(spec)) + spec

norm = spm.SentencePieceNormalizer(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
for label, candidate in (("model proto", model), ("spec only", spec)):
    try:
        norm.load_from_serialized_proto(candidate)
        print("loaded:", label)
        break
    except Exception as e:
        print("failed:", label, str(e)[:120])
else:
    raise SystemExit(1)

ok = 0
for key, val in sorted(RULES.items()):
    got = norm.normalize("x" + key + "y")[2:-1]
    want = "\u2581" if val is None else val
    ok += got == want
    print(f"{key!r} -> {got!r} {'OK' if got == want else 'FAIL'}")
print("round-trip:", ok, "/", len(RULES))
print("units:", SIZE, "blob bytes:", len(blob))
print(base64.b64encode(blob).decode())
