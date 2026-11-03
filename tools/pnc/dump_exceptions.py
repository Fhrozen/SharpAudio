"""Dump the exception table (codepoints whose rule entry differs from plain NFKC).

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/dump_exceptions.py
"""

import unicodedata

import sentencepiece as sp

tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
MARKER = "\u2581"

exceptions = {}
for cp in range(0x1, 0x110000):
    if 0xD800 <= cp <= 0xDFFF:
        continue
    body = tok.normalize("x" + chr(cp) + "y")[2:-1]
    flag = body.startswith(MARKER)
    repl = body[len(MARKER):] if flag else body
    if repl != unicodedata.normalize("NFKC", chr(cp)):
        exceptions[cp] = (repl, flag)

bmp = [cp for cp in exceptions if cp < 0x10000]
print(f"exceptions: {len(exceptions)}, BMP: {len(bmp)}, above BMP: {len(exceptions) - len(bmp)}")

for cp in sorted(exceptions):
    repl, flag = exceptions[cp]
    print(f"{cp} {hex(cp)} {unicodedata.category(chr(cp))} {'B' if flag else '-'} {repl!r}")
