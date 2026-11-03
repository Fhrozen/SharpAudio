"""Field dump for the xlm-roberta sp.model, to see which protobuf fields it carries.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/probe_fields.py
"""

import struct
import sys

MODEL = sys.argv[1] if len(sys.argv) > 1 else "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model"


def read_fields(buf):
    i = 0
    while i < len(buf):
        key, i = read_varint(buf, i)
        wire = key & 7
        if wire == 0:
            value, i = read_varint(buf, i)
        elif wire == 2:
            length, i = read_varint(buf, i)
            value = buf[i:i + length]
            i += length
        elif wire == 5:
            value = struct.unpack("<f", buf[i:i + 4])[0]
            i += 4
        else:
            raise ValueError(f"unsupported wire type {wire}")
        yield key >> 3, wire, value


def read_varint(buf, i):
    value = 0
    shift = 0
    while True:
        byte = buf[i]
        i += 1
        value |= (byte & 0x7F) << shift
        shift += 7
        if not byte & 0x80:
            return value, i


counts = {}
first = {}
for field, wire, value in read_fields(open(MODEL, "rb").read()):
    counts[field] = counts.get(field, 0) + 1
    first.setdefault((field, wire), value)

print("fields present (field, wire, count):")
for field in sorted(counts):
    wire = next(w for f, w in first if f == field)
    print(f"  {field} wire={wire} count={counts[field]}")

print("\nscalar-ish fields:")
for (field, wire), value in sorted(first.items()):
    if wire == 0:
        print(f"  field {field} = {value}")

print("\nfirst piece entry:")
piece = first.get((1, 2), b"")
for f, w, v in read_fields(piece):
    print(f"  piece field {f} wire={w}: {v if w == 5 else (v.decode('utf-8', 'replace') if w == 2 else v)}")
