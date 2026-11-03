"""Compile a small charsmap with the real trainer, dump it as base64, and print the expectations
under the C# contract (collapse space runs + trim). Also reports whether the multilingual blob
uses the -1 whitespace flag."""

import base64, os, struct, tempfile
import sentencepiece as spm

TSV = """61\t41\t# a => A
7A\t5A\t# z => Z
61 62\t58 59\t# ab => XY
63 64\t\t# cd => removed
C3 A9\t65\t# é => e
20\t20\t# space => boundary
2028\t20\t# ( => boundary
"""
work = tempfile.mkdtemp()
path = os.path.join(work, "rules.tsv")
corpus = os.path.join(work, "corpus.txt")
open(path, "w").write(TSV)
open(corpus, "w").write("a z ab cd e ( \nab z\n")
spm.SentencePieceTrainer.train(input=corpus, model_prefix=os.path.join(work, "tiny"), vocab_size=10,
                               model_type="char", normalization_rule_tsv=path)
data = open(os.path.join(work, "tiny.model"), "rb").read()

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

def blob_of(model_bytes):
    spec = next(v for f, wt, v in fields(model_bytes) if f == 3 and wt == 2)
    return next(sv for sf, swt, sv in fields(spec) if sf == 2 and swt == 2)

blob = blob_of(data)
n = struct.unpack_from("<I", blob, 0)[0]
units = [struct.unpack_from("<I", blob, 4 + i * 4)[0] for i in range(n // 4)]
block = blob[4 + n:]
print("units:", n // 4, "block:", block)
print("BASE64_START")
print(base64.b64encode(blob).decode())
print("BASE64_END")

FLAG, MASK = 0x80000000, 0x7FFFFFFF

def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base

def longest(key):
    node, best, val = 0, 0, None
    for i in range(len(key)):
        node ^= offset(units[node]) ^ key[i]
        if node >= len(units): break
        u = units[node]
        if (u & 0xFF) != key[i]: break
        if (u >> 8) & 1:
            lp = node ^ offset(u)
            if lp >= len(units): break
            leaf = units[lp]
            if leaf & FLAG:
                best, val = i + 1, leaf & MASK
    return best, val

def clen(b, i):
    c = b[i]
    return 1 if c < 0xC0 else (2 if c < 0xE0 else (3 if c < 0xF0 else 4))

def normalize(s):
    b = s.encode(); out = []; i = 0
    while i < len(b):
        ln, val = longest(b[i:])
        if ln == 0:
            ln = clen(b, i); out.append(b[i:i+ln].decode("utf-8", "replace"))
        elif val == MASK:
            out.append(" ")
        else:
            out.append(block[val:block.find(b"\x00", val)].decode())
        i += ln
    text = "".join(out)
    return " ".join(w for w in text.split(" ") if w)

norm = spm.SentencePieceNormalizer(model_file=os.path.join(work, "tiny.model"))
for probe in ["xay", "xzy", "xab y", "xcdy", "x y", "xqy", " ay ", "xÃ©y", "x\u2028y", "a  b"]:
    print(f"{probe!r} -> C# {normalize(probe)!r}   ref {norm.normalize(probe)!r}")

big = blob_of(open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read())
m = struct.unpack_from("<I", big, 0)[0]
mu = [struct.unpack_from("<I", big, 4 + i * 4)[0] for i in range(m // 4)]
print("multilingual units:", m // 4, "has -1 flag value:", any(u & 0x80000000 and (u & 0x7FFFFFFF) == 0x7FFFFFFF for u in mu))
