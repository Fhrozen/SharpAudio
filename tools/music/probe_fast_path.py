"""Settle the BPE fast path, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_fast_path.py

Ordinary prompts agree between a plain greedy BPE and the reference, so only input built from pieces that
are already in the vocab can show the difference. If the reference returns the whole sequence when it is in
the vocab, a run of 27 markers resolves to one id; if it splits to characters first, the same run resolves
to several.
"""

import json
import pathlib

import tokenizers

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
TOKENIZER = BUNDLE / "tokenizer" / "tokenizer.json"
data = json.loads(TOKENIZER.read_text(encoding="utf-8"))
vocab = data["model"]["vocab"]
merges = [tuple(m) for m in data["model"]["merges"]]
ranks = {p: i for i, p in enumerate(merges)}
inv = {v: k for k, v in vocab.items()}
reference = tokenizers.Tokenizer.from_file(str(TOKENIZER))

marker = "\u2581"


def greedy(pieces):
    pieces = list(pieces)
    while True:
        best_rank, best_pair = None, None
        for i in range(len(pieces) - 1):
            rank = ranks.get((pieces[i], pieces[i + 1]))
            if rank is not None and (best_rank is None or rank < best_rank):
                best_rank, best_pair = rank, (pieces[i], pieces[i + 1])
        if best_pair is None:
            break
        merged = best_pair[0] + best_pair[1]
        out, i = [], 0
        while i < len(pieces):
            if i + 1 < len(pieces) and (pieces[i], pieces[i + 1]) == best_pair:
                out.append(merged)
                i += 2
            else:
                out.append(pieces[i])
                i += 1
        pieces = out
    return [vocab.get(p, 3) for p in pieces]


print("=== runs of the word-start marker ===")
for run in range(2, 30):
    seq = marker * run
    ids = reference.encode(seq, add_special_tokens=False).ids
    fast = [vocab[seq]] if seq in vocab else None
    greedy_ids = greedy(list(seq))
    print(f"  {run}: vocab={vocab.get(seq)}, reference={ids} {[inv.get(i) for i in ids]}, "
          f"greedy={greedy_ids}, fast={fast}")
