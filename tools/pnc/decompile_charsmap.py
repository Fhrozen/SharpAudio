"""Decompile the model's precompiled charsmap (trie + normalized block).

Blob layout: <trie size, 4 bytes little-endian><double-array trie><normalized block, NUL-terminated>.
Keys are UTF-8 strings, values are offsets into the normalized block, so rules can map multi-char
sequences.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/decompile_charsmap.py
"""

import base64
import json
import struct

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])

FLAG = 0x80000000
VALUE_MASK = 0x00FFFFFF   # bits 24-30 hold the label, so the value must be masked separately
trie_size = struct.unpack_from("<I", cm, 0)[0]
trie = cm[4:4 + trie_size]
normalized = cm[4 + trie_size:]
print(f"trie bytes: {trie_size} ({trie_size // 4} units), normalized block: {len(normalized)}")

units = [struct.unpack_from("<I", trie, i * 4)[0] for i in range(trie_size // 4)]


def value(u):
    return u & VALUE_MASK


def walk(node, key, depth):
    if depth > 40:
        return
    for c in range(256):
        base = value(units[node])
        if base == 0:
            continue
        child = base + c
        if child >= len(units):
            continue
        if value(units[child]) == node:
            new_key = key + bytes([c])
            if units[child] & FLAG:
                # value == -1 is the whitespace flag; otherwise it is an offset into the block
                offset = value(units[child])
                end = normalized.find(b"\x00", offset)
                yield new_key, normalized[offset:end]
            yield from walk(child, new_key, depth + 1)


entries = list(walk(0, b"", 0))
print(f"entries: {len(entries)}")
multi = [e for e in entries if len(e[0]) > 1]
print(f"multi-char keys: {len(multi)}")

for key, val in sorted(entries)[:40]:
    print(f"  {key.decode('utf-8', 'replace')!r} -> {val.decode('utf-8', 'replace')!r}")

print("\nmulti-char examples:")
for key, val in sorted(multi)[:40]:
    print(f"  {key.decode('utf-8', 'replace')!r} -> {val.decode('utf-8', 'replace')!r}")
