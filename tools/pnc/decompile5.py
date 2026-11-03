"""Decompile the precompiled charsmap with darts-clone's unit layout:
bit 31 = leaf flag, bit 8 = has_leaf, bits 0-7 = label, bits 10-30 = offset (bit 9 = scale flag).
Transition: node ^= offset(node) ^ c, valid when check(node) == parent, i.e. node ^ offset(node) == parent.
Values live in leaf units at node ^ offset(node); -1 is the whitespace flag.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/decompile5.py
"""

import base64
import json
import struct

MARKER = "\u2581"
d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
trie_size = struct.unpack_from("<I", cm, 0)[0]
units = [struct.unpack_from("<I", cm, 4 + i * 4)[0] for i in range(trie_size // 4)]
normalized = cm[4 + trie_size:]
FLAG = 0x80000000
VALUE_MASK = (1 << 31) - 1


def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base


edges = 0
for i, u in enumerate(units):
    if u & FLAG:
        continue
    for c in range(256):
        child = i ^ offset(u) ^ c
        if child >= len(units):
            continue
        cu = units[child]
        if child ^ offset(cu) == i and (cu & 0xFF) == c:
            edges += 1
print(f"valid edges: {edges}")


def walk(node, key, depth):
    if depth > 40:
        return
    u = units[node]
    if u & FLAG:
        return
    off = offset(u)
    if (u >> 8) & 1:
        leaf = units[node ^ off]
        v = leaf & VALUE_MASK
        yield key, None if v == VALUE_MASK else normalized[v:normalized.find(b"\x00", v)]
    for c in range(256):
        child = node ^ off ^ c
        if child >= len(units):
            continue
        cu = units[child]
        if child ^ offset(cu) == node and (cu & 0xFF) == c:
            yield from walk(child, key + bytes([c]), depth + 1)


entries = list(walk(0, b"", 0))
print(f"entries: {len(entries)}  flagged: {sum(1 for _, v in entries if v is None)}")
multi = [e for e in entries if len(e[0]) > 1]
print(f"multi-char keys: {len(multi)}")

import sentencepiece as spm

sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")

mismatch = 0
for key, val in entries:
    src = key.decode("utf-8")
    out = sp.normalize("x" + src + "y")
    body = out[2:-1]
    flag = body.startswith(MARKER)
    repl = body[len(MARKER):] if flag else body
    if (None if flag else repl) != val.decode("utf-8"):
        mismatch += 1
        if mismatch <= 5:
            print(f"  mismatch {src!r}: table={val!r}")
print(f"verified {len(entries)} entries, mismatches: {mismatch}")

print("\nsample:")
for key, val in sorted(entries)[:15]:
    print(f"  {key.decode('utf-8', 'replace')!r} -> {'WS' if val is None else repr(val.decode('utf-8', 'replace'))}")
print("multi-char sample:")
for key, val in sorted(multi)[:15]:
    print(f"  {key.decode('utf-8', 'replace')!r} -> {'WS' if val is None else repr(val.decode('utf-8', 'replace'))}")
