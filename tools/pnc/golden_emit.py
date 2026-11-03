"""Emit C#-ready golden expectations (normalized words + pieces) for the multilingual model.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/golden_emit.py
"""

import json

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
]

for text in CASES:
    norm = tok.normalize(text)
    words = [w for w in norm.split(" ") if w]
    grouped = [" ".join(tok.encode(w, out_type=str)) for w in words]
    print(json.dumps({"text": text, "words": words, "grouped": grouped}, ensure_ascii=False))

print("\nfacts:")
print("vocab_size", tok.piece_size())
print("unk", tok.unk_id(), "bos", tok.bos_id(), "eos", tok.eos_id(), "pad", tok.pad_id())
special = {tok.unk_id(), tok.bos_id(), tok.eos_id(), tok.pad_id()}
print("max_piece_length", max(len(tok.id_to_piece(i)) for i in range(tok.piece_size()) if i not in special))
print("byte_pieces", sum(1 for i in range(tok.piece_size()) if tok.is_byte(i)))
