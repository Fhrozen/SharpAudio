"""Determine the darts unit layout empirically by testing which value mask makes
child.check == parent for the real blob.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/find_mask.py
"""

import base64
import json
import struct

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
size_le = struct.unpack_from("<I", cm, 0)[0]
size_be = struct.unpack_from(">I", cm, 0)[0]
print(f"header LE={size_le} BE={size_be}")

for order, name in (("<", "LE"), (">", "BE")):
    n = size_le
    if n % 4 or n > len(cm) - 4:
        continue
    units = [struct.unpack_from(order + "I", cm, 4 + i * 4)[0] for i in range(n // 4)]
    for mask, mname in ((0x00FFFFFF, "value=24 bits"), (0x7FFFFFFF, "value=31 bits")):
        edges = 0
        for i in range(len(units)):
            base = units[i] & mask
            if base == 0:
                continue
            for c in range(256):
                child = base + c
                if child < len(units) and (units[child] & mask) == i:
                    edges += 1
        print(f"header LE, units {name} {mname}: units={len(units)} valid edges={edges}")
