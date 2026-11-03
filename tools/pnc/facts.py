import json, struct
import sentencepiece as spm

path = "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model"
sp = spm.SentencePieceProcessor(model_file=path)
special = ("<unk>", "<s>", "</s>", "<pad>")
print("vocab", sp.vocab_size(), "unk", sp.unk_id(), "bos", sp.bos_id(), "eos", sp.eos_id(), "pad", sp.pad_id())
print("max piece len (non-special by name):", max(len(sp.id_to_piece(i)) for i in range(sp.vocab_size()) if sp.id_to_piece(i) not in special))
print("byte pieces:", sum(1 for i in range(sp.vocab_size()) if sp.id_to_piece(i).startswith("<0x")))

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

data = open(path, "rb").read()
pieces, spec = [], None
for f, wt, v in fields(data):
    if f == 1 and wt == 2: pieces.append(v)
    if f == 3 and wt == 2: spec = v
print("pieces read:", len(pieces))
for name in ["<s>", "<pad>", "</s>", "<unk>", "<mask>"]:
    idx = next((j for j, pv in enumerate(pieces) if pv.decode() == name), None)
    print(name, "index", idx, "type", [v for f2, w2, v in fields(pv) if f2 == 3])
sub = {sf: (swt, sv) for sf, swt, sv in fields(spec)}
print("spec name:", sub[1][1].decode(), "charsmap:", len(sub[2][1]), "trie bytes:", struct.unpack_from("<I", sub[2][1], 0)[0])
print("trie multiple of 1024:", struct.unpack_from("<I", sub[2][1], 0)[0] % 1024 == 0)
tj = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
print("model keys:", list(tj["model"].keys()), "vocab len:", len(tj["model"]["vocab"]))
