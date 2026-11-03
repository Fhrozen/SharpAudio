import struct
import sentencepiece as spm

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

data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()
pieces = []
for f, wt, v in fields(data):
    if f == 1 and wt == 2:
        e = {f2: v2 for f2, w2, v2 in fields(v)}
        pieces.append((e.get(1, b"").decode(), e.get(2, 0.0), e.get(3, None)))
print("piece count:", len(pieces))
named = [p for p in pieces if p[0].startswith("<") and p[0].endswith(">")]
print("angle-bracket pieces:", named[:12])
sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
print("ids:", {sp.id_to_piece(i): i for i in range(6)})
print("normalize('<mask>'):", repr(sp.normalize("x<mask>y")[2:-1]))
print("encode('<mask>'):", sp.encode("x<mask>y", out_type=str))
