"""Verify the rule table is embedded in sp.model itself (NormalizerSpec), and that the
trie values are plain block offsets with no special flag - i.e. 'flagged' entries are
simply rules whose replacement is a space.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/verify_table.py
"""

import base64
import json
import struct

MARKER = "\u2581"
d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
print("normalizer spec from tokenizer.json:", {k: v for k, v in d["normalizer"].items() if k != "precompiled_charsmap"})

n = struct.unpack_from("<I", cm, 0)[0]
raw = cm[4:4 + n]
block = cm[4 + n:]
units = [struct.unpack_from("<I", raw, i * 4)[0] for i in range(n // 4)]
FLAG = 0x80000000
VALUE_MASK = (1 << 31) - 1


def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base


def walk_key(key):
    node = 0
    for ch in key:
        node ^= offset(units[node]) ^ ch
        u = units[node]
        if node >= len(units) or (u & 0xFF) != ch:
            return None
    u = units[node]
    if not ((u >> 8) & 1):
        return None
    leaf = units[node ^ offset(u)]
    if not (leaf & FLAG):
        return None
    return leaf & VALUE_MASK


import sentencepiece as spm

sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")

tested = 0
mismatch = 0
for cp in range(1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    src = chr(cp)
    out = sp.normalize("x" + src + "y")
    body = out[2:-1]
    if body == src:
        continue
    v = walk_key(src.encode())
    if v is None:
        continue
    tested += 1
    end = block.find(b"\x00", v)
    got = block[v:end].decode("utf-8")
    if got != body:
        mismatch += 1
        if mismatch <= 5:
            print(f"  mismatch {src!r}: table={got!r} api={body!r}")
print(f"tested {tested} keys, mismatches: {mismatch}")
print("block starts:", block[:12])
