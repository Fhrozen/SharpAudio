"""Decide how much of the model's precompiled rule table a C# implementation needs.

Reference behaviour (nmt_nfkc): each char maps to its NFKC form, to the word marker (a word
separator), or to nothing (dropped). This measures how many chars deviate from plain NFKC, which
decides whether a small exception table is enough instead of shipping the 237 KB rule table.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_rule_table.py
"""

import sys
import unicodedata

import sentencepiece as sp

MODEL = sys.argv[1] if len(sys.argv) > 1 else "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model"

tokenizer = sp.SentencePieceProcessor(model_file=MODEL)
MARKER = "\u2581"

separator = {}
dropped = {}
keep = 0
exceptions = []

for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    ch = chr(cp)
    out = tokenizer.normalize(ch)
    nfkc = unicodedata.normalize("NFKC", ch)

    if out == MARKER:
        separator.setdefault(unicodedata.category(ch), []).append(cp)
    elif out == "":
        dropped.setdefault(unicodedata.category(ch), []).append(cp)
    elif out == nfkc:
        keep += 1
    else:
        exceptions.append((cp, out, nfkc, unicodedata.category(ch)))

print(f"total:      {keep + sum(len(v) for v in separator.values()) + sum(len(v) for v in dropped.values()) + len(exceptions)}")
print(f"keep NFKC:  {keep}")
print(f"separator:  {sum(len(v) for v in separator.values())}")
print(f"dropped:    {sum(len(v) for v in dropped.values())}")
print(f"exception:  {len(exceptions)}")

print("\nseparators (map to the word marker):")
for category, cps in sorted(separator.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps]}")

print("\ndropped (map to nothing):")
for category, cps in sorted(dropped.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps]}")

print(f"\nexceptions, BMP only: {sum(1 for cp, *_ in exceptions if cp < 0x10000)}")
for cp, out, nfkc, category in exceptions:
    if cp < 0x10000:
        print(f"  {hex(cp)} {category}: ref={out!r} nfkc={nfkc!r}")
