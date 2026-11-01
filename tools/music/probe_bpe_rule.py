"""Which BPE merge rule the reference uses, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_bpe_rule.py

Two variants of the same algorithm: after finding the lowest-rank pair, merge every occurrence of it in
one pass, or merge only the leftmost occurrence and re-evaluate. They agree on ordinary text and differ
on a run of repeated pieces, so a run is the probe. This also checks whether a merge is applied when the
merged piece is not in the vocab, which the reference must decide too.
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
unk = vocab[data["model"]["unk_token"]]
reference = tokenizers.Tokenizer.from_file(str(TOKENIZER))


def bpe(pieces, merge_all):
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
        out = []
        i = 0
        while i < len(pieces):
            if (pieces[i], pieces[i + 1] if i + 1 < len(pieces) else None) == best_pair:
                out.append(merged)
                i += 2
                if not merge_all:
                    out.extend(pieces[i:])
                    break
            else:
                out.append(pieces[i])
                i += 1
        pieces = out
    return [vocab.get(p, unk) for p in pieces]


print("=== repeated-piece runs: merge-all vs merge-leftmost ===")
for text in ("▁" * 27, "▁" * 12, "aa aa", "th th", "▁a ▁a", "a piano and strings over a slow beat",
             "lo-fi hip hop with vinyl crackle", "café naïve — em dash, émoji"):
    ref = reference.encode(text, add_special_tokens=False).ids
    pieces = list(text.replace(" ", "▁"))
    all_occ = bpe(pieces, merge_all=True)
    leftmost = bpe(pieces, merge_all=False)
    print(f"  {text!r}")
    print(f"    reference  {ref}")
    print(f"    merge-all  {all_occ} {'match' if all_occ == ref else 'DIFFER'}")
    print(f"    leftmost   {leftmost} {'match' if leftmost == ref else 'DIFFER'}")
    if ref != all_occ:
        print(f"    reference pieces: {[inv.get(i) for i in ref]}")
        print(f"    merge-all pieces: {[inv.get(i) for i in all_occ]}")
