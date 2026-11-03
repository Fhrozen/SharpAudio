"""Dump raw units and test the layout against a known rule so the mapping is pinned down.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/dump_units.py
"""

import base64
import json
import struct

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
n = struct.unpack_from("<I", cm, 0)[0]
raw = cm[4:4 + n]
block = cm[4 + n:]
print("normalized block first 64 bytes:", block[:64])
print("first 16 units (raw bytes, LE int):")
for i in range(16):
    b = raw[i * 4:i * 4 + 4]
    v = struct.unpack("<I", b)[0]
    print(f"  unit {i}: bytes={b.hex()} LE={v:#010x} BE={struct.unpack('>I', b)[0]:#010x}")

# find where 'x' (0x78) maps: normalize('x') should be identity, so no rule.
# find a rule for 'Ａ' (U+FF21 -> 'A'): key bytes ef bc a1, value offset of 'A\0'.
import sentencepiece as spm

sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
key = "Ａ".encode()
print("key bytes:", key.hex())
print("normalized 'xＡy':", repr(sp.normalize("xＡy")))
# locate 'A\0' in the block
off = block.find(b"A\x00")
print("offset of 'A\\0' in block:", off)

# search for a unit whose value equals that offset
hits = [i for i in range(n // 4) if (struct.unpack("<I", raw, )[0] if False else struct.unpack_from("<I", raw, i * 4)[0]) & 0x00FFFFFF == off]
print("units whose low 24 bits equal that offset:", hits[:10])
for i in hits[:10]:
    print(f"  unit {i}: {struct.unpack_from('<I', raw, i * 4)[0]:#010x}")
