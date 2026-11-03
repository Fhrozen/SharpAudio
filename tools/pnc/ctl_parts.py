import struct
data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()
def varint(b, p):
    v = 0; s = 0
    while True:
        x = b[p]; p += 1
        v |= (x & 0x7F) << s
        if not (x & 0x80): return v, p
        s += 7
def fields(msg):
    p = 0
    while p < len(msg):
        key, p = varint(msg, p)
        wt = key & 7
        if wt == 0:
            v, p = varint(msg, p); yield key >> 3, wt, v
        elif wt == 2:
            ln, p = varint(msg, p); yield key >> 3, wt, msg[p:p+ln]; p += ln
        elif wt == 5:
            yield key >> 3, wt, struct.unpack_from("<I", msg, p)[0]; p += 4
        else: break
parts = []
for f, wt, v in fields(data):
    if f == 1 and wt == 2:
        name, ptype = b"", None
        for sf, swt, sv in fields(v):
            if sf == 1 and swt == 2: name = sv
            elif sf == 3 and swt == 0: ptype = sv
        parts.append((name, ptype))
print("parts:", len(parts))
ctl = [(n, t) for n, t in parts if any(c < 0x20 for c in n)]
print("control-named parts:", [(repr(n.decode()), t) for n, t in ctl][:20], "count", len(ctl))
print("parts with explicit type:", [(repr(n.decode()), t) for n, t in parts if t is not None])
