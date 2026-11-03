"""Decide how much of the model's precompiled rule table a C# implementation needs.

Reference behaviour (nmt_nfkc): whitespace/control are removed, most chars map to their NFKC form.
This tests whether "NFKC + drop-table + strip leading space" reproduces the table exactly, which
would avoid shipping a 237 KB asset.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_normalizer_rules.py
"""

import sys
import unicodedata

import sentencepiece as sp

MODEL = sys.argv[1] if len(sys.argv) > 1 else "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model"

tokenizer = sp.SentencePieceProcessor(model_file=MODEL)
MARKER = "\u2581"


def ref(cp):
    return tokenizer.normalize(chr(cp)).replace(MARKER, "")


keep = drop = space = nfkc_plus_space = other = 0
other_examples = []
drop_by_category = {}
space_by_category = {}

for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    ch = chr(cp)
    reference = ref(cp)
    nfkc = unicodedata.normalize("NFKC", ch)

    if reference == "":
        drop += 1
        drop_by_category.setdefault(unicodedata.category(ch), []).append(cp)
    elif reference == nfkc:
        keep += 1
    elif reference == nfkc.lstrip(" ") and nfkc.startswith(" "):
        nfkc_plus_space += 1
    else:
        other += 1
        if len(other_examples) < 25:
            other_examples.append((cp, reference, nfkc))

print(f"total:          {keep + drop + nfkc_plus_space + other}")
print(f"keep (== NFKC): {keep}")
print(f"drop (empty):   {drop}")
print(f"nfkc + leading space stripped: {nfkc_plus_space}")
print(f"unexplained:    {other}")

print("\nchars dropped, by category:")
for category, cps in sorted(drop_by_category.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps[:14]]}")

print("\nchars explained only by a leading space in NFKC, by category:")
counts = {}
for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    ch = chr(cp)
    reference = ref(cp)
    nfkc = unicodedata.normalize("NFKC", ch)
    if reference != "" and reference != nfkc and reference == nfkc.lstrip(" ") and nfkc.startswith(" "):
        counts.setdefault(unicodedata.category(ch), []).append(cp)
for category, cps in sorted(counts.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps[:14]]}")

print("\nunexplained examples:")
for cp, reference, nfkc in other_examples:
    print(f"  {hex(cp)} {unicodedata.category(chr(cp))}: ref={reference!r} nfkc={nfkc!r}")
