"""Byte-fallback probe: a character that is absent from the vocab, so the hex-piece lookup is the only
path that can resolve it. Run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_fallback.py

Confirms the values GemmaBpeTokenizerGoldenTests asserts for the byte-fallback case.
"""

import pathlib
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))

import tokenizers

import spike_tokenizer as sp

state = sp.load()
reference = tokenizers.Tokenizer.from_file(str(sp.TOKENIZER))

for sample in ("ƹ", "▁ƹ", "aƹb", "ǅ", "\x00"):
    ids = sp.bpe(sp.normalize(sample, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    ref_ids = reference.encode(sample, add_special_tokens=False).ids
    print(f"{sample!r} bytes {[b for b in sample.encode('utf-8')]} -> {ids} reference {ref_ids} "
          f"[{'match' if ids == ref_ids else 'DIFFER'}]")
