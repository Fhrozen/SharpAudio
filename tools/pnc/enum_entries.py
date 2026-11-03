import struct

data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()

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
        elif wt == 5:
            yield key >> 3, wt, struct.unpack_from("<I", msg, p)[0]; p += 4
        else: raise SystemExit("wt")

spec = next(v for f, wt, v in fields(data) if f == 3 and wt == 2)
cm = next(sv for sf, swt, sv in fields(spec) if sf == 2 and swt == 2)
n = struct.unpack_from("<I", cm, 0)[0]
units = [struct.unpack_from("<I", cm, 4 + i*4)[0] for i in range(n//4)]
block = cm[4+n:]
FLAG = 0x80000000; VM = (1 << 31) - 1

def off(u):
    b = u >> 10
    return b << 8 if (u & (1 << 9)) else b

entries = []
def dfs(node, key, depth):
    if depth > 60 or node >= len(units): return
    u = units[node]
    if u & FLAG: return
    o = off(u)
    if (u >> 8) & 1:
        lp = node ^ o
        if lp < len(units) and units[lp] & FLAG:
            v = units[lp] & VM
            entries.append((key, None if v == VM else block[v:block.find(b"\x00", v)]))
    for c in range(1, 256):
        child = node ^ o ^ c
        if child >= len(units): continue
        if units[child] & FLAG: continue
        if (units[child] & 0xFF) == c:
            dfs(child, key + bytes([c]), depth + 1)

dfs(0, b"", 0)
print("entries:", len(entries), "flagged:", sum(1 for _, v in entries if v is None))
print("multi-char keys:", sum(1 for k, _ in entries if len(k) > 1))
print("max key bytes:", max((len(k) for k, _ in entries), default=0))
print("empty replacements:", sum(1 for _, v in entries if v == b""))
print("space replacements:", sum(1 for _, v in entries if v == b" "))
print("sample multi-char:", [(k.decode('utf-8','replace'), (v.decode('utf-8','replace') if v is not None else 'WS')) for k, v in sorted(entries)[:12]])
