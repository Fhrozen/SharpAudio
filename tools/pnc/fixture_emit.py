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
open(os.path.join(work, "rules.tsv"), "w").write(TSV)
open(os.path.join(work, "corpus.txt"), "w").write("a z ab cd e ( \nab z\n")
spm.SentencePieceTrainer.train(input=os.path.join(work, "corpus.txt"), model_prefix=os.path.join(work, "tiny"),
                               vocab_size=10, model_type="char", normalization_rule_tsv=os.path.join(work, "rules.tsv"))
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

spec = next(v for f, wt, v in fields(data) if f == 3 and wt == 2)
sub = {sf: (swt, sv) for sf, swt, sv in fields(spec)}
blob = sub[2][1]
n = struct.unpack_from("<I", blob, 0)[0]
print("name:", sub[1][1].decode(), "units:", n // 4, "block:", blob[4 + n:])
print("blob bytes:", len(blob))
print("B64:", base64.b64encode(blob).decode())
