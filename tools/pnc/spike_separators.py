"""Which characters the reference treats as word separators.

SentencePiece rule entries carry a replacement string plus an is_whitespace flag. Per-char
normalize() shows the replacement; the flag is only visible in context. This derives the separator
set from context so a C# implementation can size what it needs.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_separators.py
"""

import unicodedata

import sentencepiece as sp

tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
MARKER = "\u2581"

separators = {}
kept = 0
dropped = 0
exceptions = []

for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    ch = chr(cp)
    out = tok.normalize("a" + ch + "b").replace(MARKER, "|")
    nfkc = unicodedata.normalize("NFKC", ch)

    if out == "|a|b":
        separators.setdefault(unicodedata.category(ch), []).append(cp)
    elif out == "|a" + nfkc + "b":
        kept += 1
    elif out == "|ab":
        dropped += 1
    else:
        exceptions.append((cp, out, "|a" + nfkc + "b", unicodedata.category(ch)))

print(f"total:      {kept + sum(len(v) for v in separators.values()) + dropped + len(exceptions)}")
print(f"kept NFKC:  {kept}")
print(f"separator:  {sum(len(v) for v in separators.values())}")
print(f"dropped:    {dropped}")
print(f"exception:  {len(exceptions)}")

print("\nseparators, by category:")
for category, cps in sorted(separators.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps[:20]]}")

print(f"\nexceptions in the BMP: {sum(1 for cp, *_ in exceptions if cp < 0x10000)}")
for cp, out, expect, category in exceptions:
    if cp < 0x10000:
        print(f"  {hex(cp)} {category}: got={out!r} nfkc={expect!r}")
