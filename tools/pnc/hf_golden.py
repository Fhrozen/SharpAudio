"""Golden expectations from the HF tokenizers pipeline (what the C# tokenizer implements):
normalizer rule table + WhitespaceSplit + Metaspace. Prints per-word piece groups."""
import json
from tokenizers import Tokenizer

tok = Tokenizer.from_file("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json")
print("normalizer:", tok.normalizer)
print("pre_tokenizer:", tok.pre_tokenizer)
print("post_processor:", tok.post_processor)

texts = [
    "hello, world.",
    "the quick brown fox jumps over the lazy dog.",
    "guten tag, wie geht es dir?",
    "bonjour comment allez vous aujourd hui",
    "café naïve, despite being mid March, it snowed.",
    "mixed CASE Words here",
    "emoji 😀 test",
    "U.S.A. funding, and itma was a radio comedy programme.",
    "they're here, they're there, they're everywhere.",
    "hello\tworld",
    "a—b",
    "<s>",
    "die katze schläft und der hund bellt laut",
    "l'école est fermée mais les enfants jouent dehors",
    "ＡＢＣ ㈱ グーグル",
    "ﬁne ﬂow, the ½ cup, the £5 note",
    "a‮b",
    "İstanbul",
    "ǅ",
    "  a  b ",
    "a\x01b",
    "a\x00b",
    "a|b",
    "a～b",
    "a¨b",
]

out = []
for t in texts:
    enc = tok.encode(t, add_special_tokens=False)
    toks = enc.tokens
    groups = []
    cur = []
    for tk in toks:
        if tk.startswith("\u2581"):
            if cur: groups.append(cur)
            cur = [tk]
        else:
            cur.append(tk)
    if cur: groups.append(cur)
    rec = {"text": t, "tokens": toks, "groups": [" ".join(g) for g in groups]}
    out.append(rec)
    print(json.dumps(rec, ensure_ascii=False))

json.dump(out, open("/tmp/hf_golden.json", "w"), ensure_ascii=False)
