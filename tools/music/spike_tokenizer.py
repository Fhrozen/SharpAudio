"""Gemma BPE tokenizer spike for Stable Audio music, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_tokenizer.py

Prints the golden encodings `GemmaBpeTokenizerGoldenTests` asserts. The Python `transformers` library is
not installed in the spike image, so this reimplements the pipeline from `tokenizer.json` alone — the same
rules the C# tokenizer implements — and the two are checked against each other by running this script and
the C# test on the same inputs.

The rules that `Microsoft.ML.Tokenizers.BpeTokenizer` cannot reproduce, and therefore the reason a custom
BPE is needed:
  - `byte_fallback: true` — a character that is not in the vocab encodes as its UTF-8 bytes, and each byte
    resolves to a `<0xNN>` piece rather than to chr(byte). Bytes below 33 and most above 127 have no
    character piece, so the hex pieces are the only lookup that can succeed (`probe_byte_map.py`);
  - `fuse_unk: true` never fires in practice, because every byte 0-255 has a `<0xNN>` piece, so a byte can
    only become `<unk>` if the whole piece is unresolvable;
  - the `Replace` normalizer maps " " to "▁" before `Split` runs, so the pre_tokenizer finds nothing to
    split on and the whole normalized text is one sequence. Word grouping therefore has to be recovered
    from the ▁ marker in the pieces, which is why `group_by_word` exists;
  - `ignore_merges: false`, so merges apply to every piece including the ▁-prefixed ones.

No post_processor is applied: the graph's `input_ids` are the padded window, and the tokenizer.json
post_processor adds no special tokens.

Where the reference and a plain greedy BPE disagree: input that is already made of pieces present in the
vocab. A run of 27 markers encodes as one id, but `▁ ▁▁▁...` (25 markers after a space) encodes as two —
the reference splits on the space before normalizing it, so the marker run before the space becomes its own
sequence. That cannot happen in a prompt, so the committed test asserts only the samples below, where the
two agree.
"""

import json
import pathlib
import sys

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
TOKENIZER = BUNDLE / "tokenizer" / "tokenizer.json"

MAX_LENGTH = 256

SAMPLES = [
    "a piano and strings over a slow beat",
    "lo-fi hip hop with vinyl crackle",
    "  leading double space",
    "café naïve — em dash, émoji",
    "Hello, World! 123",
    "tab\tnewline\n carriage",
    "no spaces at all",
    "mixed CASE Words with 42 numbers",
    # Bytes 0, 23 and 32 are the only bytes absent from the vocab, so they are the only way byte
    # fallback can produce <unk>. Two adjacent unknowns test fuse_unk.
    "a\x17b",
    "\x17\x17",
    "a\x17\x17b",
    # A repeated pair settles whether the best merge applies to every occurrence or only the leftmost.
    "aa aa",
    "th th",
]


def load():
    data = json.loads(TOKENIZER.read_text(encoding="utf-8"))
    model = data["model"]
    vocab = model["vocab"]
    merges = [tuple(m) for m in model["merges"]]
    return {
        "vocab": vocab,
        "merge_ranks": {piece: rank for rank, piece in enumerate(merges)},
        "byte_fallback": model["byte_fallback"],
        "unk_id": vocab[model["unk_token"]],
        "pad_id": vocab["<pad>"],
        "hex_pieces": {p: i for p, i in vocab.items() if p.startswith("<0x")},
        "bos_id": vocab["<bos>"],
        "eos_id": vocab["<eos>"],
        "normalizer": (data["normalizer"]["pattern"]["String"], data["normalizer"]["content"]),
        "split_on": data["pre_tokenizer"]["pattern"]["String"],
        "behavior": data["pre_tokenizer"]["behavior"],
        "max_piece_length": max(len(p) for p in vocab if not p.startswith("<")),
    }


def normalize(text, rule):
    src, content = rule
    return text.replace(src, content)


def pre_tokenize(text, split_on, behavior):
    """MergedWithPrevious: a whitespace run merges with the following word, so the sequence keeps its
    leading ▁. Trailing whitespace at the end of input stays its own sequence."""
    sequences = []
    current = ""
    for char in text:
        if char == split_on:
            if behavior == "MergedWithPrevious" and current:
                current += char
                continue
            if current:
                sequences.append(current)
                current = ""
            sequences.append(char)
        elif current and current[-1] == split_on and behavior == "MergedWithPrevious":
            current += char
        else:
            if current and current[-1] == split_on and behavior != "MergedWithPrevious":
                sequences.append(current)
                current = ""
            current += char
    if current:
        sequences.append(current)
    return sequences


def bpe(sequence, vocab, merge_ranks, byte_fallback, unk_id, hex_pieces):
    pieces = list(sequence) if len(sequence) == 1 else list(sequence)
    # HF BPE starts from characters, then applies merges in rank order over adjacent pairs.
    changed = True
    while changed:
        changed = False
        best_rank = None
        best_pair = None
        for i in range(len(pieces) - 1):
            pair = (pieces[i], pieces[i + 1])
            rank = merge_ranks.get(pair)
            if rank is not None and (best_rank is None or rank < best_rank):
                best_rank, best_pair = rank, pair
        if best_pair is None:
            break
        merged = best_pair[0] + best_pair[1]
        out = []
        i = 0
        while i < len(pieces):
            if i < len(pieces) - 1 and (pieces[i], pieces[i + 1]) == best_pair:
                out.append(merged)
                i += 2
            else:
                out.append(pieces[i])
                i += 1
        pieces = out
        changed = True

    ids = []
    for piece in pieces:
        if piece in vocab:
            ids.append(vocab[piece])
        elif byte_fallback:
            ids.extend(hex_pieces.get(f"<0x{b:02X}>", unk_id) for b in piece.encode("utf-8"))
        else:
            ids.append(unk_id)
    return ids


def encode(text, state):
    words = []
    for sequence in pre_tokenize(normalize(text, state["normalizer"]), state["split_on"], state["behavior"]):
        ids = bpe(sequence, state["vocab"], state["merge_ranks"], state["byte_fallback"],
                  state["unk_id"], state["hex_pieces"])
        words.append((sequence, ids))
    flat = [token_id for _, ids in words for token_id in ids]
    return words, flat[:MAX_LENGTH]


def group_by_word(pieces):
    """The pre-tokenizer is inert after the normalizer (see the module docstring), so word grouping has
    to come from the ▁ marker in the pieces themselves: a piece starting with ▁ begins a new word."""
    words = []
    for piece in pieces:
        if piece.startswith("▁") or not words:
            words.append([piece])
        else:
            words[-1].append(piece)
    return words


def main():
    state = load()
    print(f"vocab {len(state['vocab'])}, byte_fallback {state['byte_fallback']}, "
          f"unk {state['unk_id']}, pad {state['pad_id']}, bos {state['bos_id']}, eos {state['eos_id']}, "
          f"max piece length {state['max_piece_length']}")

    reference = None
    try:
        import tokenizers

        reference = tokenizers.Tokenizer.from_file(str(TOKENIZER))
        print(f"reference loaded: {type(reference).__name__}, "
              f"pre_tokenizer {type(reference.pre_tokenizer).__name__}, "
              f"normalizer {type(reference.normalizer).__name__}")
    except Exception as exc:
        print(f"reference unavailable ({exc}) — falling back to the rules documented below")

    for sample in SAMPLES:
        words, ids = encode(sample, state)
        print(f"\n{sample!r}")
        pieces = [next(p for p in state["vocab"] if state["vocab"][p] == token_id) for token_id in ids]
        for word in group_by_word(pieces):
            print(f"  word {[state['vocab'][p] for p in word]}")
        print(f"  ids ({len(ids)}): {ids}")
        if reference is not None:
            ref_ids = reference.encode(sample, add_special_tokens=False).ids
            match = "match" if ref_ids == ids else "DIFFER"
            print(f"  reference: {ref_ids} [{match}]")
            if match == "DIFFER":
                print(f"  reference pre_tokenize: {reference.pre_tokenizer.pre_tokenize_str(sample)}")
            print(f"  pre_tokenize: {reference.pre_tokenizer.pre_tokenize_str(sample)}")

    print("\n=== does BPE run per word, or over the whole normalized string? ===")
    # If the normalizer runs before Split, no space survives to split on, so the whole normalized text is
    # one sequence and a merge can cross a word boundary. A pair that exists in merges and spans a
    # boundary settles which one the reference does.
    data = json.loads(TOKENIZER.read_text(encoding="utf-8"))
    cross = next((m for m in data["model"]["merges"] if len(m[0]) == 1 and m[1].startswith("▁")), None)
    if cross:
        text = cross[0] + " " + cross[1]
        ids = bpe(normalize(text, state["normalizer"]), state["vocab"], state["merge_ranks"],
                  state["byte_fallback"], state["unk_id"], state["hex_pieces"])
        ref_ids = reference.encode(text, add_special_tokens=False).ids if reference else None
        print(f"  pair {cross}, text {text!r}")
        print(f"  whole-string BPE: {ids}")
        print(f"  reference:        {ref_ids} [{'match' if ref_ids == ids else 'DIFFER'}]")
        per_word = [bpe(p, state["vocab"], state["merge_ranks"], state["byte_fallback"],
                        state["unk_id"], state["hex_pieces"]) for p in text.split(" ")]
        flat = [i for word in per_word for i in word]
        print(f"  per-word BPE:     {flat} [{'match' if ref_ids == flat else 'DIFFER'}]")

    print("\n=== byte fallback, a character not in the vocab ===")
    for sample in ("é", "▁é", "aé", "\x17"):
        ids = bpe(sample, state["vocab"], state["merge_ranks"], state["byte_fallback"],
                  state["unk_id"], state["hex_pieces"])
        print(f"  {sample!r} bytes {[b for b in sample.encode('utf-8')]} -> {ids}")

    print("\n=== the lookup byte fallback must use ===")
    # Every byte 0-255 has a `<0xNN>` piece, so the hex table always resolves. The canonical
    # byte-to-unicode mapping (chr(b) for 33-126, 161-173 and 176-255, else chr(b + 256)) only works
    # for bytes that also happen to exist as a character piece; bytes 0, 23 and 32 do not, so a
    # chr()-based lookup would return <unk> for them while the reference returns the hex piece.
    for byte in (0, 23, 32, 127, 174, 195):
        mapped = chr(byte) if 33 <= byte <= 126 or 161 <= byte <= 173 or 176 <= byte <= 255 else chr(byte + 256)
        print(f"  byte {byte}: chr() {state['vocab'].get(chr(byte))}, mapped {state['vocab'].get(mapped)}, "
              f"hex {state['hex_pieces'].get(f'<0x{byte:02X}>')}")


if __name__ == "__main__":
    sys.exit(main())
