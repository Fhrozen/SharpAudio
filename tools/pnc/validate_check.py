"""Reference-style trie validation applied to a hand-built blob and the real multilingual blob.

Reference validate(max_value_limit): root label 0, no leaf, non-zero offset, ((0 ^ offset) | 0xFF) < size;
every transition node's (i ^ offset) | 0xFF stays in the array; a has-leaf node's target must be a leaf;
every leaf value must be < the block size.
"""
import struct

FLAG = 0x80000000

def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base

def validate(units, block_size):
    root = units[0]
    if (root & FLAG) or (root & 0xFF) != 0 or ((root >> 8) & 1) or offset(root) == 0 or ((0 ^ offset(root)) | 0xFF) >= len(units):
        return "root invalid"
    for i in range(1, len(units)):
        u = units[i]
        if u & FLAG:
            if (u & 0x7FFFFFFF) >= block_size:
                return f"leaf value out of range at {i}"
        else:
            if ((i ^ offset(u)) | 0xFF) >= len(units):
                return f"node reference out of bounds at {i}"
            if (u >> 8) & 1 and not (units[i ^ offset(u)] & FLAG):
                return f"has-leaf target is not a leaf at {i}"
    return None

units = [0] * 256
units[0] = 1 << 10
units[96] = (1 << 10) | (1 << 8) | 0x61
units[97] = FLAG | 0x7FFFFFFF
print("hand-built blob:", validate(units, 1))

def rv(b, p):
    r = 0; s = 0
    while p < len(b):
        x = b[p]; p += 1
        r |= (x & 0x7F) << s
        if not (x & 0x80): break
        s += 7
    return r, p

def fields(msg):
    p = 0
    while p < len(msg):
        key, p = rv(msg, p)
        wt = key & 7
        if wt == 0:
            v, p = rv(msg, p); yield key >> 3, wt, v
        elif wt == 2:
            ln, p = rv(msg, p); yield key >> 3, wt, msg[p:p+ln]; p += ln
        else: raise SystemExit("wt")

data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()
spec = next(v for f, wt, v in fields(data) if f == 3 and wt == 2)
blob = next(sv for sf, swt, sv in fields(spec) if sf == 2 and swt == 2)
n = struct.unpack_from("<I", blob, 0)[0]
real = [struct.unpack_from("<I", blob, 4 + i * 4)[0] for i in range(n // 4)]
print("real blob:", validate(real, len(blob) - 4 - n))

fixture = base64 = __import__("base64").b64decode(
    "AAQAAACEAAAgDQAAAQAAgAMAAIAFAACAZA0AAAAAAIAIAACAgwwDAMKoAgCpBQAACgAAgICkAgCoPQAADwAAAA4AAAARAAAAEAAAABMAAAASAAAAFQAAABQAAAAXAAAAFgAAABkAAAAYAAAAGwAAABoAAAAdAAAAHAAAAB8AAAAeAAAAIQAAACAAAAAjAAAAIgAAACUAAAAkAAAAJwAAACYAAAApAAAAKAAAACsAAAAqAAAALQAAACwAAAAvAAAALgAAADEAAAAwAAAAMwAAADIAAAA1AAAANAAAADcAAAA2AAAAOQAAADgAAAA7AAAAOgAAAD0AAAA8AAAAPwAAAD4AAABhDQEAQAAAAGOMAABCAAAARQAAAEQAAABHAAAARgAAAEkAAABIAAAASwAAAEoAAABNAAAATAAAAE8AAABOAAAAUQAAAFAAAABTAAAAUgAAAFUAAABUAAAAVwAAAFYAAABZAAAAWAAAAFsAAAB6cQEAXQAAAFwAAABfAAAAXgAAAGEAAABilQEAYwAAAGIAAABlAAAAZAAAAGcAAABmAAAAaQAAAGgAAABrAAAAagAAAG0AAABsAAAAbwAAAG4AAABxAAAAcAAAAHMAAAByAAAAdQAAAHQAAAB3AAAAdgAAAHkAAAB4AAAAewAAAHoAAAB9AAAAfAAAAH8AAAB+AAAAgQAAAIAAAACDAAAAggAAAIUAAACEAAAAhwAAAIYAAACJAAAAiAAAAIsAAACKAAAAjQAAAIwAAACPAAAAjgAAAJEAAACQAAAAkwAAAJIAAACVAAAAlAAAAJcAAACWAAAAmQAAAJgAAACbAAAAmgAAAJ0AAACcAAAAnwAAAJ4AAAChAAAAoAAAAKMAAACiAAAApQAAAKQAAACnAAAApgAAAKkAAACoAAAAqwAAAKoAAACtAAAArAAAAK8AAACuAAAAsQAAALAAAACzAAAAsgAAALUAAAC0AAAAtwAAALYAAAC5AAAAuAAAALsAAAC6AAAAvQAAALwAAAC/AAAAvgAAAMEAAADAAAAAwwAAAOI8AQDFAAAAxAAAAMcAAADGAAAAyQAAAMgAAADLAAAAygAAAM0AAADMAAAAzwAAAM4AAADRAAAA0AAAANMAAADSAAAA1QAAANQAAADXAAAA1gAAANkAAADYAAAA2wAAANoAAADdAAAA3AAAAN8AAADeAAAA4QAAAOAAAADDpAEA4gAAAOUAAADkAAAA5wAAAOYAAADpAAAA6AAAAOsAAADqAAAA7QAAAOwAAADvAAAA7gAAAPEAAADwAAAA8wAAAPIAAAD1AAAA9AAAAPcAAAD2AAAA+QAAAPgAAAD7AAAA+gAAAP0AAAD8AAAA/wAAAP4AAAAAIABBAFhZAFoAZQA="
)
fn = struct.unpack_from("<I", fixture, 0)[0]
fu = [struct.unpack_from("<I", fixture, 4 + i * 4)[0] for i in range(fn // 4)]
print("fixture blob:", validate(fu, len(fixture) - 4 - fn))
