"""Compile a small charsmap with the real trainer and dump the blob as base64 for the C# unit test."""

import base64
import os
import struct
import tempfile

import sentencepiece as spm

TSV = """61\t41\t# a => A
7A\t5A\t# z => Z
61 62\t58 59\t# ab => XY
63 64\t\t# cd => removed
C3 A9\t65\t# é => e
20\t20\t# space => space
2028\t20\t# ( => space
"""

work = tempfile.mkdtemp()
path = os.path.join(work, "rules.tsv")
corpus = os.path.join(work, "corpus.txt")
with open(path, "w") as f:
    f.write(TSV)
with open(corpus, "w") as f:
    f.write("a z ab cd e ( \nab z\n")

spm.SentencePieceTrainer.train(
    input=corpus,
    model_prefix=os.path.join(work, "tiny"),
    vocab_size=10,
    model_type="char",
    normalization_rule_tsv=path,
)

data = open(os.path.join(work, "tiny.model"), "rb").read()


def rv(b, p):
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
        key, p = rv(msg, p)
        wt = key & 7
        if wt == 0:
            v, p = rv(msg, p)
            yield key >> 3, wt, v
        elif wt == 2:
            ln, p = rv(msg, p)
            yield key >> 3, wt, msg[p:p + ln]
            p += ln
        elif wt == 5:
            yield key >> 3, wt, struct.unpack_from("<I", msg, p)[0]
            p += 4
        else:
            raise SystemExit(f"wire type {wt}")


spec = next(v for f, wt, v in fields(data) if f == 3 and wt == 2)
print("spec subfields:", [(f, wt, (len(v) if isinstance(v, bytes) else v)) for f, wt, v in fields(spec)])
blob = next(sv for sf, swt, sv in fields(spec) if sf == 2 and swt == 2)
n = struct.unpack_from("<I", blob, 0)[0]
print("blob bytes:", len(blob), "trie bytes:", n, "units:", n // 4, "block:", len(blob) - 4 - n)
print("base64:")
print(base64.b64encode(blob).decode())

norm = spm.SentencePieceNormalizer(model_file=os.path.join(work, "tiny.model"))
for probe in ["xay", "xzy", "xab y", "xcdy", "xéy", "x y", "x(y", "xayb"]:
    print(repr(probe), "->", repr(norm.normalize(probe)))
