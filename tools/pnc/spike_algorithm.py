"""Settle the reference normalizer algorithm and the size of the table C# needs.

Uses a left context that cannot compose with a combining mark ('x') so each char's table entry and
whitespace flag can be read independently. Then tests two candidate algorithms on a corpus.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_algorithm.py
"""

import random
import unicodedata

import sentencepiece as sp

tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
MARKER = "\u2581"

table = {}
for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    out = tok.normalize("x" + chr(cp) + "y")
    if out == MARKER + "x" + MARKER + "y":
        table[cp] = ("", True)
    elif out == MARKER + "x" + MARKER + chr(cp) + "y":
        table[cp] = (chr(cp), True)
    elif out == MARKER + "xy":
        table[cp] = ("", False)
    elif out == MARKER + "x" + chr(cp) + "y":
        table[cp] = (chr(cp), False)
    else:
        repl = out[len(MARKER) + 1:-1]
        table[cp] = (repl, out == MARKER + "x" + MARKER + repl + "y")

flagged = sum(1 for _, f in table.values() if f)
dropped = sum(1 for r, f in table.values() if r == "")
differs = sum(1 for cp, (r, f) in table.items() if r != unicodedata.normalize("NFKC", chr(cp)))
print(f"codepoints: {len(table)}")
print(f"flagged:    {flagged}")
print(f"dropped:    {dropped}")
print(f"entry != NFKC(char): {differs}")

corpus = [
    "hello, world.",
    "die katze schl\u00e4ft und der hund bellt laut",
    "Bonjour, comment \u00e7a va ?",
    "caf\u00e9 au lait",
    "\uff66\uff75\uff71\uff71 width",
    "hello\tworld",
    "x\u0300y",
    "a\u0300b",
    "e\u0301 acute",
    "x\u0301y",
    "a\u00a8b",
    "x\u00a8y",
    "\u010d test",
    "\u03a9mega",
    "\u00bd cup",
    "\u2103 reply",
    "\u2460 first",
    "\u7236 in law",
    "\u1e17 accent",
    "\uff21 \uff22 \uff23",
    "x\u037ay",
    "x\u00b4y",
    "x\uff5ey",
    "x|y",
    "x\u0000y",
    "x\u0001y",
    "x\u00a0y",
    "Hello, \u4e16\u754c.",
    "\u041f\u0440\u0438\u0432\u0435\u0442, \u043c\u0438\u0440!",
    "\u3053\u3093\u306b\u3061\u306f\u3001\u4e16\u754c\u3002",
    "\u0627\u0644\u0639\u0631\u0628\u064a\u0629, \u0627\u0644\u0644\u063a\u0629",
    "\u1100 \u1161 \u11a8",
    "\u0e8b Thai compose",
    "\u0344 combining",
    "\u0345 combining",
    "\u32FF squared",
    "\uA7F2 modifier",
    "\uFDFA Arabic ligature",
    "\uFFFD replacement",
    "\u2581 block",
    "\u2044 fraction",
    "\u0be7 Sinhala digit",
    "\u1f06 Greek iota",
    "\u00ad soft hyphen",
    "x\u200by",
    "x\u2028y",
    "x\u2029y",
    "x\u3000y",
    "x\u007Cy",
    "x\uff5cy",
    "x\u00a7y",
    "x\u00b0y",
    "\u0144 \u00f1",
    "\u2126 omega",
    "\u212b angstrom",
    "\u2160 roman",
    "\u2488 parenthesized",
    "\u2605 star",
    "\u2665 heart",
    "\u267f wheelchair",
    "\u10000 linear",
    "\u10400 deseret",
    "\u1D400 math",
    "\u20000 CJK",
    "\uFFFFF private",
    "\u10FFFF private",
]

random.seed(11)
random_chars = [chr(cp) for cp in range(0x20, 0x11000) if not (0xD800 <= cp <= 0xDFFF)]
for _ in range(600):
    corpus.append("".join(random.choice(random_chars) for _ in range(random.randint(1, 12))))

def entry(cp):
    return table.get(cp, (chr(cp), False))


def per_char_table(s):
    out = [MARKER]
    for ch in s:
        repl, flag = entry(ord(ch))
        if flag:
            out.append(MARKER)
        out.append(repl)
    return "".join(out)

def nfkc_then_table(s):
    normalized = unicodedata.normalize("NFKC", s)
    out = [MARKER]
    for ch in normalized:
        repl, flag = entry(ord(ch))
        if flag:
            out.append(MARKER)
        out.append(repl)
    return "".join(out)

m1 = m2 = 0
for s in corpus:
    reference = tok.normalize(s)
    if reference != per_char_table(s):
        m1 += 1
        print(f"MISMATCH {s!r}: ref={reference!r} per_char={per_char_table(s)!r}")
    if reference != nfkc_then_table(s):
        m2 += 1

print(f"\ncorpus: {len(corpus)} strings")
print(f"per-char table only, mismatches:      {m1}")
print(f"NFKC(whole) then table, mismatches:   {m2}")
