"""Find the layout of the precompiled charsmap by locating a known mapping (space -> marker).

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/probe_charsmap2.py
"""

import base64
import json

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
marker = "\u2581".encode("utf-8")

print("charsmap bytes:", len(cm))

positions = []
start = 0
while True:
    i = cm.find(marker, start)
    if i < 0:
        break
    positions.append(i)
    start = i + 1
print("marker occurrences:", len(positions), positions[:10])

for i in positions[:6]:
    print(f"  at {i}: preceding 12 bytes = {cm[i-12:i].hex()}  following 6 = {cm[i:i+6].hex()}")

# also look at the very beginning
print("first 64 bytes:", cm[:64].hex())
