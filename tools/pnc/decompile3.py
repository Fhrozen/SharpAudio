"""Decompile the precompiled charsmap using the darts.h layout:
bit 31 = leaf flag, bits 24-30 = label, bits 0-23 = offset (internal) or value (leaf).
Transition: child = node ^ offset ^ c, valid when check(child) == node and label(child) == c.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/decompile3.py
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
LOW = 0x00FFFFFF

edges = 0
for i, u in enumerate(units):
    if u & FLAG:
        continue
    off = u & LOW
    for c in range(256):
        child = i ^ off ^ c
        if child >= len(units):
            continue
        cu = units[child]
        if (cu & LOW) == i and ((cu >> 24) & 0x7F) == c:
            edges += 1
print(f"valid edges: {edges}")

leaves = 0
for i, u in enumerate(units):
    if u & FLAG:
        leaves += 1
print(f"leaf units: {leaves}")


def walk(node, key, depth):
    if depth > 40:
        return
    u = units[node]
    if u & FLAG:
        return
    off = u & LOW
    for c in range(256):
        child = node ^ off ^ c
        if child >= len(units):
            continue
        cu = units[child]
        if (cu & LOW) == node and ((cu >> 24) & 0x7F) == c:
            new_key = key + bytes([c])
            if cu & FLAG:
                v = cu & 0x7FFFFFFF
                if v == 0x7FFFFFFF:
                    yield new_key, None
                else:
                    end = normalized.find(b"\x00", v)
                    yield new_key, normalized[v:end]
            yield from walk(child, new_key, depth + 1)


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
