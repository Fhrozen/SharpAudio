"""Determine the layout of the model's precompiled charsmap.

Known mappings from normalize() are used as anchors: U+00A8 -> combining diaeresis with the
whitespace flag, U+00A7 -> marker only, U+0061 -> 'a' unflagged.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/probe_charsmap3.py
"""

import base64
import json

import sentencepiece as sp

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
tok = sp.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")

print("charsmap bytes:", len(cm))

targets = {
    0x61: "a",
    0xA8: "\u0308",
    0xA7: "",
    0x20: "",
    0x300: "\u0300",
    0x32FF: "\u32FF",
}

for cp, repl in targets.items():
    needle = repl.encode("utf-8")
    hits = []
    start = 0
    while needle and start < len(cm):
        i = cm.find(needle, start)
        if i < 0:
            break
        hits.append(i)
        start = i + 1
    print(f"U+{cp:04X} -> {repl!r}: {len(hits)} hits, first {hits[:5]}")
    if hits:
        i = hits[0]
        print(f"   context: {cm[max(0,i-10):i].hex()} | {cm[i:i+len(needle)+6].hex()}")

print("\nfirst 48 bytes:", cm[:48].hex())
