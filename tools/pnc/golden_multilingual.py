"""Golden expectations for the multilingual tokenizer: normalization + per-word segmentation.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/golden_multilingual.py
"""

import sentencepiece as sp

MODEL = "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model"
tok = sp.SentencePieceProcessor(model_file=MODEL)

CASES = [
    "hello, world.",
    "the quick brown fox jumps over the lazy dog.",
    "guten tag, wie geht es dir?",
    "bonjour comment allez vous aujourd hui",
    "café naïve, despite being mid March, it snowed.",
    "mixed CASE Words here",
    "emoji 😀 test",
    "U.S.A. funding, and itma was a radio comedy programme.",
    "one two three four five six seven eight nine ten",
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
]

print("case | normalized | pieces (space-joined)")
for text in CASES:
    norm = tok.normalize(text)
    pieces = " ".join(tok.encode(text, out_type=str))
    words = [w for w in norm.split(" ") if w]
    grouped = [" ".join(tok.encode(w, out_type=str)) for w in words]
    print(f"{text!r} | {norm!r} | {pieces}")
    print(f"   words: {grouped}")
