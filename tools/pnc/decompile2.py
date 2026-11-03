"""Confirm the darts check-based unit layout, decompile the charsmap and verify against
the Python API's normalize() so the extracted table is known-good.

Unit layout (darts.h): bit 31 = leaf flag, bits 24-30 = label, bits 0-23 = value (leaf) or check.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/decompile2.py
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
CHECK_MASK = 0x00FFFFFF

base = {}
bad = 0
for i, u in enumerate(units):
    if u & FLAG:
        continue
    p = u & CHECK_MASK
    if p >= len(units):
        bad += 1
        continue
    want = i - ((u >> 24) & 0x7F)
    if p in base:
        if base[p] != want:
            bad += 1
    else:
        base[p] = want
print(f"non-leaf units: {sum(1 for u in units if not (u & FLAG))}, base conflicts: {bad}")


def decode(node, key, depth):
    if depth > 40:
        return
    b = base.get(node)
    if b is None:
        return
    for c in range(256):
        child = b + c
        if child >= len(units):
            continue
        if (units[child] & CHECK_MASK) == node and ((units[child] >> 24) & 0x7F) == c:
            new_key = key + bytes([c])
            if units[child] & FLAG:
                v = units[child] & CHECK_MASK
                if v == CHECK_MASK:
                    yield new_key, None
                else:
                    end = normalized.find(b"\x00", v)
                    yield new_key, normalized[v:end]
            yield from decode(child, new_key, depth + 1)


entries = list(decode(0, b"", 0))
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
