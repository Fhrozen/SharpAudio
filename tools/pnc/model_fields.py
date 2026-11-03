"""Check whether sp.model carries the normalizer spec (field 2) with the precompiled charsmap,
and count multi-char keys in the rule table.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/model_fields.py
"""

import struct

data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()


def read_varint(b, p):
    result = 0
    shift = 0
    while p < len(b):
        x = b[p]
        p += 1
        result |= (x & 0x7F) << shift
        if not (x & 0x80):
            break
        shift += 7
    return result, p


def fields(msg):
    p = 0
    while p < len(msg):
        key, p = read_varint(msg, p)
        wt = key & 7
        if wt == 0:
            v, p = read_varint(msg, p)
            yield key >> 3, wt, v
        elif wt == 2:
            ln, p = read_varint(msg, p)
            yield key >> 3, wt, msg[p:p + ln]
            p += ln
        elif wt == 5:
            yield key >> 3, wt, struct.unpack_from("<I", msg, p)[0]
            p += 4
        else:
            raise SystemExit(f"wire type {wt}")


counts = {}
spec = None
for f, wt, v in fields(data):
    counts[f] = counts.get(f, 0) + 1
    if f == 2 and wt == 2 and spec is None:
        spec = v
print("top-level field counts:", counts)
if spec is None:
    print("no normalizer spec field in sp.model")
else:
    for f, wt, v in fields(spec):
        if f == 1:
            print("normalizer name:", v.decode() if isinstance(v, bytes) else v)
        elif f == 2:
            print("precompiled_charsmap bytes:", len(v))
        else:
            print("spec field", f, wt, v)
