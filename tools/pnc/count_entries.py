"""Count rule entries in the trie embedded in sp.model using the verified layout.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/count_entries.py
"""

import struct

data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()


def read_varint(b, p):
    r = 0
    s = 0
    while p < len(b):
        x = b[p]
        p += 1
        r |= (x & 0x7F) << s
        if not (x & 0x80):
            break
        s += 7
    return r, p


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


spec = next(v for f, wt, v in fields(data) if f == 3 and wt == 2)
cm = next(sv for sf, swt, sv in fields(spec) if sf == 2 and swt == 2)
n = struct.unpack_from("<I", cm, 0)[0]
units = [struct.unpack_from("<I", cm, 4 + i * 4)[0] for i in range(n // 4)]
block = cm[4 + n:]
FLAG = 0x80000000
VALUE_MASK = (1 << 31) - 1


def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base


entries = []


def walk(node, key, depth):
    if depth > 60:
        return
    u = units[node]
    if u & FLAG:
        return
    off = offset(u)
    if (u >> 8) & 1:
        leaf_pos = node ^ off
        if leaf_pos < len(units) and units[leaf_pos] & FLAG:
            v = units[leaf_pos] & VALUE_MASK
            if v == VALUE_MASK:
                entries.append((key, None))
            else:
                end = block.find(b"\x00", v)
                entries.append((key, block[v:end]))
    for c in range(1, 256):
        child = node ^ off ^ c
        if child >= len(units):
            continue
        cu = units[child]
        if (cu & 0xFF) == c:
            walk(child, key + bytes([c]), depth + 1)


walk(0, b"", 0)
print(f"entries: {len(entries)}  flagged: {sum(1 for _, v in entries if v is None)}")
print(f"multi-char keys: {sum(1 for k, _ in entries if len(k) > 1)}")
print(f"max key bytes: {max(len(k) for k, _ in entries)}")
print(f"empty replacements: {sum(1 for _, v in entries if v == b'')}")
print(f"space replacements: {sum(1 for _, v in entries if v == b' ')}")
