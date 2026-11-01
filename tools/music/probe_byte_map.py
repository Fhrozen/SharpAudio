"""Byte-fallback lookup rule, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_byte_map.py

BPE works on Unicode characters, not bytes: a character that is in the vocab is used directly, and byte
fallback only runs for a character that is NOT in the vocab. When it runs, each UTF-8 byte resolves to a
`<0xNN>` piece, not to chr(byte) — bytes below 33 and most above 127 have no character piece, so the hex
pieces are the only lookup that can succeed. This prints which table the reference actually uses.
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

print("=== characters not in the vocab: which piece does fallback pick? ===")
for char in ("\x17", "\x00", "\u00a0", "\u0100", "\u0120", "\u2028", "\u2029"):
    ids = reference.encode(char, add_special_tokens=False).ids
    print(f"  {char!r} in vocab: {vocab.get(char)} -> reference {ids} {[inv.get(i) for i in ids]}")

print("\n=== fuse_unk: two adjacent unknowns ===")
for sample in ("\x17\x17", "a\x17\x17b"):
    ids = reference.encode(sample, add_special_tokens=False).ids
    print(f"  {sample!r} -> {ids} {[inv.get(i) for i in ids]}")

print("\n=== byte pieces participate in merges? ===")
merges = data["model"]["merges"]
hex_pieces = {p for p in vocab if p.startswith("<0x")}
involved = [m for m in merges if m[0] in hex_pieces or m[1] in hex_pieces]
print(f"  merges involving a hex piece: {len(involved)}; first: {involved[:3]}")
