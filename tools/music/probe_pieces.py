"""Prints the per-word pieces for the golden samples so the committed C# test can assert them as text.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_pieces.py

Word grouping comes from the ▁ marker, exactly as GemmaBpeTokenizer.Encode does it.
"""

import pathlib
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))

import spike_tokenizer as sp

state = sp.load()

for sample in sp.SAMPLES:
    words, ids = sp.encode(sample, state)
    print(f"{sample!r}")
    for sequence, word_ids in words:
        pieces = [next(p for p in state["vocab"] if state["vocab"][p] == token_id) for token_id in word_ids]
        print(f"  {[state['vocab'][p] for p in pieces]} {pieces}")
    print(f"  ids {ids}")
