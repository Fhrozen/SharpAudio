"""Validate the trie layout by walking keys for codepoints that must have a rule
(NFKC differs from identity) and comparing against sp.normalize().

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/pin_layout2.py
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
LOW24 = (1 << 24) - 1
VALUE_MASK = (1 << 31) - 1


def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base


def has_leaf(u):
    return ((u >> 8) & 1) == 1


def label(u):
    return u & 0xFF


sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")


def walk_key(key):
    node = 0
    for ch in key:
        node ^= offset(units[node]) ^ ch
        u = units[node]
        if node >= len(units) or label(u) != ch:
            return None
    u = units[node]
    if not has_leaf(u):
        return None
    leaf = units[node ^ offset(u)]
    if not (leaf & FLAG):
        return None
    return leaf & VALUE_MASK


tested = 0
ok = 0
flag_ok = 0
for cp in range(1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    src = chr(cp)
    out = sp.normalize("x" + src + "y")
    body = out[2:-1]
    if body == src:
        continue          # identity, no rule expected
    v = walk_key(src.encode())
    if v is None:
        continue          # key may be part of a longer rule; skip
    tested += 1
    if v == VALUE_MASK:
        if body.startswith(MARKER):
            flag_ok += 1
        continue
    end = block.find(b"\x00", v)
    got = block[v:end].decode("utf-8")
    want = body[len(MARKER):] if body.startswith(MARKER) else body
    if got == want:
        ok += 1

print(f"tested {tested} keys, value matches {ok}, flag matches {flag_ok}")
