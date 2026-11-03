"""Classify the model's rule table per character: keep, drop, or map to space.

The xlm-roberta sp.model normalizer is `nmt_nfkc` with a 237 KB precompiled table. This decides
how much of that table a C# implementation needs: if every character is either kept as its NFKC
form, dropped, or turned into a space, then NFKC plus a small exception table is enough.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_normalizer.py
"""

import sys
import unicodedata

import sentencepiece as sp

MODEL = sys.argv[1] if len(sys.argv) > 1 else "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model"

tokenizer = sp.SentencePieceProcessor(model_file=MODEL)
MARKER = "\u2581"

keep = drop = space = other = 0
other_examples = []
space_by_category = {}
drop_by_category = {}

for cp in range(0x1, 0x10000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    ch = chr(cp)
    reference = tokenizer.normalize(ch).replace(MARKER, "")
    nfkc = unicodedata.normalize("NFKC", ch)

    if reference == "":
        drop += 1
        drop_by_category.setdefault(unicodedata.category(ch), []).append(cp)
    elif reference == " ":
        space += 1
        space_by_category.setdefault(unicodedata.category(ch), []).append(cp)
    elif reference == nfkc:
        keep += 1
    else:
        other += 1
        if len(other_examples) < 20:
            other_examples.append((cp, reference, nfkc))

print(f"keep (== NFKC): {keep}")
print(f"drop (empty):   {drop}")
print(f"space:          {space}")
print(f"other:          {other}")

print("\nchars mapped to space, by category:")
for category, cps in sorted(space_by_category.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps[:14]]}")

print("\nchars dropped, by category:")
for category, cps in sorted(drop_by_category.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps[:14]]}")

print("\nchars that are neither kept, dropped nor mapped to space:")
for cp, reference, nfkc in other_examples:
    print(f"  {hex(cp)} {unicodedata.category(chr(cp))}: ref={reference!r} nfkc={nfkc!r}")
