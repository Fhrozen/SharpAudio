"""Debug the boundary-marker rule for a flagged char at the start of a string.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/debug_start.py
"""

import unicodedata

import sentencepiece as sp

tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
MARKER = "\u2581"

for s in ["\u00a8", "x\u00a8", "\u00a8 y", "x\u00a8y", "\u0301", "x\u0301", "\u0301 y", "hello", "x hello"]:
    print(f"{s!r} -> {tok.normalize(s)!r}")

print()
print("NFC of standalone U+0308:", repr(unicodedata.normalize("NFC", "\u0308")))
print("NFKC of U+00A8:", repr(unicodedata.normalize("NFKC", "\u00a8")))
