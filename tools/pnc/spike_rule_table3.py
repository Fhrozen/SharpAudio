"""Classify the model's rule table cleanly: whitespace-flagged, dropped, or exception.

normalize(ch) returns the marker plus the rule replacement when the entry is flagged as whitespace,
and the replacement alone otherwise. That is what the C# implementation has to reproduce, so this
counts how many entries deviate from plain NFKC.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_rule_table3.py
"""

import unicodedata

import sentencepiece as sp

tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
MARKER = "\u2581"

flagged = {}
dropped = {}
exceptions = []
plain = 0

for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    ch = chr(cp)
    out = tok.normalize(ch)
    nfkc = unicodedata.normalize("NFKC", ch)

    if out == "":
        dropped.setdefault(unicodedata.category(ch), []).append(cp)
    elif out.startswith(MARKER):
        repl = out[len(MARKER):]
        flagged.setdefault(unicodedata.category(ch), []).append((cp, repl))
    elif out == nfkc:
        plain += 1
    else:
        exceptions.append((cp, out, nfkc, unicodedata.category(ch)))

print(f"total:      {plain + sum(len(v) for v in flagged.values()) + sum(len(v) for v in dropped.values()) + len(exceptions)}")
print(f"plain NFKC: {plain}")
print(f"flagged:    {sum(len(v) for v in flagged.values())}")
print(f"dropped:    {sum(len(v) for v in dropped.values())}")
print(f"exception:  {len(exceptions)}")

print("\nflagged entries whose replacement is empty (pure separator):")
pure = [(cp, r) for v in flagged.values() for cp, r in v if r == ""]
print(f"  {len(pure)}  {[hex(cp) for cp, _ in pure]}")

print("\nflagged entries with a non-empty replacement, by category:")
by_cat = {}
for category, entries in flagged.items():
    non_empty = [e for e in entries if e[1] != ""]
    if non_empty:
        by_cat[category] = non_empty
for category, entries in sorted(by_cat.items()):
    print(f"  {category}: {len(entries)}  {[(hex(cp), r) for cp, r in entries[:12]]}")

print(f"\nexceptions in the BMP: {sum(1 for cp, *_ in exceptions if cp < 0x10000)}")
for cp, out, nfkc, category in exceptions:
    if cp < 0x10000:
        print(f"  {hex(cp)} {category}: got={out!r} nfkc={nfkc!r}")
