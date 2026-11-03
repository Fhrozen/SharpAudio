"""Brute-force the darts unit layout: try both header/word endiannesses and both value masks,
counting valid check edges (check(pos) == node, pos == node ^ offset(node) ^ c).

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/find_layout.py
"""

import base64
import json
import struct

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])

for order in ("<", ">"):
    n = struct.unpack_from(order + "I", cm, 0)[0]
    if n % 4 or n > len(cm) - 4:
        continue
    units = [struct.unpack_from(order + "I", cm, 4 + i * 4)[0] for i in range(n // 4)]
    for mask, name in ((0x7FFFFFFF, "31-bit value"), (0x00FFFFFF, "24-bit value")):
        edges = 0
        for i, u in enumerate(units):
            if u & 0x80000000:
                continue
            off = u & mask
            for c in range(256):
                pos = i ^ off ^ c
                if pos < len(units) and (units[pos] & mask) == i:
                    edges += 1
        print(f"order {order} {name}: units={len(units)} edges={edges}")
