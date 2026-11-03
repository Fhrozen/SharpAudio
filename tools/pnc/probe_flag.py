"""Find how whitespace-flagged entries are stored in the trie (leaf value encoding).

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/probe_flag.py
"""

import base64
import json
import struct

import sentencepiece as spm

MARKER = "\u2581"
d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
n = struct.unpack_from("<I", cm, 0)[0]
raw = cm[4:4 + n]
block = cm[4 + n:]
units = [struct.unpack_from("<I", raw, i * 4)[0] for i in range(n // 4)]
FLAG = 0x80000000
VALUE_MASK = (1 << 31) - 1


def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base


def has_leaf(u):
    return ((u >> 8) & 1) == 1


def walk_key(key):
    node = 0
    for ch in key:
        node ^= offset(units[node]) ^ ch
        u = units[node]
        if node >= len(units) or (u & 0xFF) != ch:
            return None
    u = units[node]
    if not has_leaf(u):
        return None
    leaf = units[node ^ offset(u)]
    if not (leaf & FLAG):
        return None
    return leaf


sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")

seen = {}
for cp in range(1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    src = chr(cp)
    out = sp.normalize("x" + src + "y")
    body = out[2:-1]
    if not body.startswith(MARKER):
        continue
    leaf = walk_key(src.encode())
    if leaf is None:
        continue
    seen.setdefault(leaf, []).append(cp)

for leaf, cps in sorted(seen.items()):
    print(f"leaf unit {leaf:#010x}: {len(cps)} codepoints, e.g. {[hex(c) for c in cps[:6]]}")
