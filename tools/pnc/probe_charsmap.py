"""Probe the layout of the model's precompiled charsmap using known mappings.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/probe_charsmap.py
"""

import base64
import json

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
print("charsmap bytes:", len(cm))
print("first 40:", cm[:40].hex())

marker = "\u2581".encode("utf-8")

for name, pat in [
    ("space->marker (len,flag after)", b"\x20\x00\x00\x00" + bytes([len(marker)]) + marker + b"\x01"),
    ("space->marker (flag,len before)", b"\x20\x00\x00\x00\x01" + bytes([len(marker)]) + marker),
    ("a->a", b"\x61\x00\x00\x00\x01a"),
    ("a->a alt", b"\x61\x00\x00\x00\x01a\x00"),
    ("a->a noflag", b"\x61\x00\x00\x00\x01a"),
]:
    print(f"{name}: {cm.find(pat)}")

# dump the region around the first occurrence of 'a' as a replacement target
idx = cm.find(b"\x61\x00\x00\x00")
print("first 0x61 entry at", idx)
print("region:", cm[idx:idx + 24].hex())

idx2 = cm.find(b"\x20\x00\x00\x00")
print("first 0x20 entry at", idx2)
print("region:", cm[idx2:idx2 + 24].hex())
