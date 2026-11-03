import struct, collections
data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()

def varint(b, p):
    v = 0
    shift = 0
    while True:
        x = b[p]
        p += 1
        v |= (x & 0x7F) << shift
        if not (x & 0x80):
            return v, p
        shift += 7

def fields(msg):
    p = 0
    while p < len(msg):
        key, p = varint(msg, p)
        wt = key & 7
        if wt == 0:
            v, p = varint(msg, p)
            yield key >> 3, wt, v
        elif wt == 2:
            ln, p = varint(msg, p)
            yield key >> 3, wt, msg[p:p + ln]
            p += ln
        elif wt == 5:
            yield key >> 3, wt, struct.unpack_from("<I", msg, p)[0]
            p += 4
        else:
            break

pieces = []
for f, wt, v in fields(data):
    if f == 1 and wt == 2:
        name, score, ptype = "", 0.0, 4
        for sf, swt, sv in fields(v):
            if sf == 1 and swt == 2: name = sv.decode()
            elif sf == 2 and swt == 5: score = struct.unpack("<f", struct.pack("<I", sv))[0]
            elif sf == 3 and swt == 0: ptype = sv
        pieces.append((name, ptype))

types = collections.Counter(t for _, t in pieces)
print("type counts:", dict(types))
print("byte-named pieces:", sum(1 for n, t in pieces if n.startswith("<0x")))
print("type 3 names sample:", [n for n, t in pieces if t == 3][:6])
