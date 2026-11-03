"""Per-word golden: normalize, split on space, encode each word. This is exactly the C# contract."""
import json
import sentencepiece as spm

sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
norm = spm.SentencePieceNormalizer(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")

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

def collapse(s):
    return " ".join(w for w in s.split(" ") if w)

records = []
for t in texts:
    n = norm.normalize(t)
    words = [w for w in n.replace("\u2581", " ").split(" ") if w]
    groups = [" ".join(sp.encode(w, out_type=str)) for w in words]
    rec = {"text": t, "words": words, "groups": groups}
    records.append(rec)
    print(json.dumps(rec, ensure_ascii=False))

