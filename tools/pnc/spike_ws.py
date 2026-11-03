"""How the reference normalizer treats whitespace inside a string.

SentencePiece normalizes the whole string, so the word marker is what separates words. This shows
which characters act as word separators and how runs of them collapse.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_ws.py
"""

import sentencepiece as sp

tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
MARKER = "\u2581"


def norm(s):
    return tok.normalize(s).replace(MARKER, "|")


for s in [
    "hello, world.",
    "hello\tworld",
    "a b",
    "a\u00a0b",
    "hello  world",
    "café",
    "ｆｕｌｌ",
    "a\u200bb",
    "a\u0000b",
    "a\u0001b",
    "  leading",
    "trailing  ",
    "a\u2017b",
    "a\u00a8b",
]:
    print(f"{s!r} -> {norm(s)!r}")
