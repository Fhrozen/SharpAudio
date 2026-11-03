"""Classify the model's rule table per character, using a sentinel that is not the marker itself.

The earlier pass replaced the marker with '|' and so misread U+007C as a separator. This uses a
sentinel that cannot appear in a rule replacement, so separator / drop / keep / exception are
decided unambiguously.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_rule_table2.py
"""

import unicodedata

import sentencepiece as sp

tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
MARKER = "\u2581"
SENTINEL = "\u00a7"

separator = {}
dropped = {}
exceptions = []
keep = 0

for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    ch = chr(cp)
    out = tok.normalize("a" + ch + "b")
    nfkc = unicodedata.normalize("NFKC", ch)

    if out == MARKER + "a" + SENTINEL + "b":
        separator.setdefault(unicodedata.category(ch), []).append(cp)
    elif out == MARKER + "ab":
        dropped.setdefault(unicodedata.category(ch), []).append(cp)
    elif out == MARKER + "a" + nfkc + "b":
        keep += 1
    else:
        exceptions.append((cp, out[len(MARKER) + 1:-1], nfkc, unicodedata.category(ch)))

print(f"total:      {keep + sum(len(v) for v in separator.values()) + sum(len(v) for v in dropped.values()) + len(exceptions)}")
print(f"keep NFKC:  {keep}")
print(f"separator:  {sum(len(v) for v in separator.values())}")
print(f"dropped:    {sum(len(v) for v in dropped.values())}")
print(f"exception:  {len(exceptions)}")

print("\nseparators, by category:")
for category, cps in sorted(separator.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps]}")

print("\ndropped, by category:")
for category, cps in sorted(dropped.items()):
    print(f"  {category}: {len(cps)}  {[hex(c) for c in cps]}")

print(f"\nexceptions in the BMP: {sum(1 for cp, *_ in exceptions if cp < 0x10000)}")
for cp, out, nfkc, category in exceptions:
    if cp < 0x10000:
        print(f"  {hex(cp)} {category}: got={out!r} nfkc={nfkc!r}")
