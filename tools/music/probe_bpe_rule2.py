"""Settle the order of normalizer, pre_tokenizer and BPE, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_bpe_rule2.py

The reference agrees with "normalizer first, then BPE over the whole normalized string" on ordinary text,
so a case built from pieces that are already in the vocab is the only way to see whether BPE takes a
whole-sequence fast path or always splits to characters first.
"""

import json
import pathlib

import tokenizers

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
TOKENIZER = BUNDLE / "tokenizer" / "tokenizer.json"
data = json.loads(TOKENIZER.read_text(encoding="utf-8"))
vocab = data["model"]["vocab"]
inv = {v: k for k, v in vocab.items()}
reference = tokenizers.Tokenizer.from_file(str(TOKENIZER))

marker = "\u2581"
for text in ("a b", "a  b", "\u2581a \u2581b", marker * 27, marker + " " + marker * 25,
             marker * 2, marker + " " + marker * 2, "a " + marker * 25):
    ids = reference.encode(text, add_special_tokens=False).ids
    print(f"  {text!r} -> {ids} {[inv.get(i) for i in ids]}")

print("\nwhole-sequence fast path?")
for piece in (marker * 27, marker * 25, marker * 2, "a", "▁b"):
    print(f"  {piece!r} in vocab: {vocab.get(piece)}")
