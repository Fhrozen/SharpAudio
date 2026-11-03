"""Print top-level field 3 (NormalizerSpec) of sp.model.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/normalizer_spec.py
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


seen = {}
for f, wt, v in fields(data):
    if f == 3 and wt == 2:
        print("field 3 payload length:", len(v))
        for sf, swt, sv in fields(v):
            print("  subfield", sf, swt, (len(sv) if isinstance(sv, bytes) else sv),
                  (sv[:40].hex() if isinstance(sv, bytes) else ""))
        break
    seen[f] = seen.get(f, 0) + 1
print("fields before 3:", seen)
