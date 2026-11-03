"""Pin down the trie mapping empirically using known rules (a->A, z->Z) and the
commonPrefixSearch style traversal (label + leaf), which does not rely on the check field.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/pin_layout.py
"""

import base64
import json
import struct

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
n = struct.unpack_from("<I", cm, 0)[0]
raw = cm[4:4 + n]
block = cm[4 + n:]
units = [struct.unpack_from("<I", raw, i * 4)[0] for i in range(n // 4)]
FLAG = 0x80000000
LOW24 = (1 << 24) - 1


def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base


def label(u):
    return u & ((1 << 31) | 0xFF)


def has_leaf(u):
    return ((u >> 8) & 1) == 1


def value(u):
    return u & ((1 << 31) - 1)


def walk_key(key):
    node = 0
    for ch in key:
        node ^= offset(units[node]) ^ ch
        u = units[node]
        if label(u) != ch:
            return None
    u = units[node]
    if not has_leaf(u):
        return None
    leaf = units[node ^ offset(u)]
    return value(leaf)


for ch, expected in ((ord("a"), "A"), (ord("z"), "Z"), (ord("A"), "A")):
    v = walk_key(bytes([ch]))
    if v is None:
        print(f"key {chr(ch)}: no leaf")
        continue
    if v == (1 << 31) - 1:
        print(f"key {chr(ch)}: whitespace flag")
        continue
    end = block.find(b"\x00", v)
    print(f"key {chr(ch)}: value offset {v} -> {block[v:end]!r} (expected {expected!r})")

print("root unit:", hex(units[0]), "offset:", offset(units[0]), "has_leaf:", has_leaf(units[0]))
