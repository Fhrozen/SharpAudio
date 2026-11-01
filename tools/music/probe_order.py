"""Which pipeline order the reference actually uses, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_order.py

Normalizer-then-split and split-then-normalizer give the same answer for ordinary prompts, so only a piece
that is already in the vocab can tell them apart. This tests both orders plus the whole-sequence fast path
against the reference on cases built to separate them.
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
    return [vocab.get(p, unk) for p in pieces]


def encode(text, normalize_first, fast_path):
    ids = []
    sequences = [text] if normalize_first else text.split(" ")
    if not normalize_first:
        sequences = [s.replace(" ", marker) for s in sequences]
    else:
        sequences = [text.replace(" ", marker)]
    for sequence in sequences:
        if fast_path and sequence in vocab:
            ids.append(vocab[sequence])
        else:
            ids.extend(greedy(list(sequence)))
    return ids


print("=== is a whole word a vocab piece? ===")
for word in ("a▁", "▁a", "a▁b", "▁piano", "piano", "hello", "hello▁world"):
    print(f"  {word!r} in vocab: {vocab.get(word)}")

print("\n=== pipeline order, against the reference ===")
for text in ("a b", "a  b", "▁a ▁b", "▁ " + marker * 25, "a piano and strings over a slow beat",
             "lo-fi hip hop with vinyl crackle", "café naïve — em dash, émoji", "Hello, World! 123",
             "tab\tnewline\n carriage", "no spaces at all", "mixed CASE Words with 42 numbers"):
    ref = reference.encode(text, add_special_tokens=False).ids
    a = encode(text, normalize_first=True, fast_path=True)
    b = encode(text, normalize_first=False, fast_path=True)
    c = encode(text, normalize_first=True, fast_path=False)
    print(f"  {text!r}")
    print(f"    reference            {ref}")
    print(f"    normalize-first+fast {a} {'match' if a == ref else 'DIFFER'}")
    print(f"    split-first+fast     {b} {'match' if b == ref else 'DIFFER'}")
    print(f"    normalize-first only {c} {'match' if c == ref else 'DIFFER'}")
