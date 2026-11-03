"""Confirm NormalizerSpec subfield numbers on both the fixture and the multilingual model."""
import base64, os, struct, tempfile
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

work = tempfile.mkdtemp()
open(os.path.join(work, "rules.tsv"), "w").write("61\t41\t# a => A\n")
open(os.path.join(work, "corpus.txt"), "w").write("a\n")
spm.SentencePieceTrainer.train(input=os.path.join(work, "corpus.txt"), model_prefix=os.path.join(work, "tiny"),
                               vocab_size=5, model_type="char", normalization_rule_tsv=os.path.join(work, "rules.tsv"))
for label, path in [("fixture", os.path.join(work, "tiny.model")),
                    ("multilingual", "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")]:
    data = open(path, "rb").read()
    for f, wt, v in fields(data):
        if f == 3 and wt == 2:
            print(label, "top-level field 3 subfields:",
                  [(sf, swt, (v.decode() if swt == 2 and sf == 1 else len(v) if swt == 2 else v)) for sf, swt, v in fields(v)])
