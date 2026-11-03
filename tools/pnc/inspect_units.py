"""Inspect raw darts units to confirm the flag/value layout before decompiling.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/inspect_units.py
"""

import base64
import struct

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json")) if False else None
import json

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
trie_size = struct.unpack_from("<I", cm, 0)[0]
trie = cm[4:4 + trie_size]
units = [struct.unpack_from("<I", trie, i * 4)[0] for i in range(trie_size // 4)]
print("first 20 units:", [hex(u) for u in units[:20]])
flagged = [i for i, u in enumerate(units) if u & 0x80000000]
print(f"flagged units: {len(flagged)}")
print("first flagged:", [(i, hex(units[i])) for i in flagged[:10]])
