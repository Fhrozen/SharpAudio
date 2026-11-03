"""Tokenizer spike for 1-800-BAD-CODE/xlm-roberta_punctuation_fullstop_truecase.

The plan assumed a BPE vocab + merges file for this model. It is not: `sp.model` is a
SentencePiece model, and `tokenizer.json` carries the same vocab as a scored list with no
merges. This script decides which segmentation the C# tokenizer must reproduce, and whether the
existing `UnigramSentencePieceTokenizer` already covers it.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spike_multilingual_tokenizer.py /refs/xlm-roberta_punctuation_fullstop_truecase/sp.model
"""

import struct
import sys

import sentencepiece as sp

MODEL = sys.argv[1] if len(sys.argv) > 1 else "/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model"

CONTROL = 1
UNKNOWN = 2
BYTE = 3
NORMAL = 4


def read_fields(buf):
    """Minimal protobuf reader: yields (field_number, wire_type, value). Same as spike_tokenizer.py."""
    i = 0
    while i < len(buf):
        key, i = read_varint(buf, i)
        wire = key & 7
        if wire == 0:
            value, i = read_varint(buf, i)
        elif wire == 2:
            length, i = read_varint(buf, i)
            value = buf[i:i + length]
            i += length
        elif wire == 5:
            value = struct.unpack("<f", buf[i:i + 4])[0]
            i += 4
        else:
            raise ValueError(f"unsupported wire type {wire}")
        yield key >> 3, wire, value


def read_varint(buf, i):
    value = 0
    shift = 0
    while True:
        byte = buf[i]
        i += 1
        value |= (byte & 0x7F) << shift
        shift += 7
        if not byte & 0x80:
            return value, i

CASES = [
    "hello, world.",
    "the quick brown fox jumps over the lazy dog.",
    "guten tag, wie geht es dir?",
    "bonjour comment allez vous aujourd hui",
    "café naïve, despite being mid March, it snowed.",
    "mixed CASE Words here",
    "emoji 😀 test",
    "U.S.A. funding, and itma was a radio comedy programme.",
    "one two three four five six seven eight nine ten",
    "they're here, they're there, they're everywhere.",
    "hello\tworld",
    "a—b",
    "<s>",
    "die katze schläft und der hund bellt laut",
    "l'école est fermée mais les enfants jouent dehors",
]

tokenizer = sp.SentencePieceProcessor(model_file=MODEL)

# serialized_model_proto returns raw bytes, so the model type and the normalizer spec are read with the
# same minimal protobuf reader the step 7 spike uses.
fields = {f: v for f, w, v in read_fields(open(MODEL, "rb").read())}
trainer = {f: v for f, w, v in read_fields(fields[2])}
normalizer = {f: v for f, w, v in read_fields(fields[3])}
print(f"vocab_type: {trainer.get(17)} (1 = bpe, 2 = unigram)")
print(f"vocab_size: {tokenizer.piece_size()}")
print("normalizer subfields:", [(f, len(v) if w == 2 else v) for f, w, v in read_fields(fields[3])])

print(f"unk_id: {tokenizer.unk_id()} bos_id: {tokenizer.bos_id()} eos_id: {tokenizer.eos_id()} pad_id: {tokenizer.pad_id()}")
special_ids = {tokenizer.unk_id(), tokenizer.bos_id(), tokenizer.eos_id(), tokenizer.pad_id()}
print(f"max piece length (non-special): {max(len(tokenizer.id_to_piece(i)) for i in range(tokenizer.piece_size()) if i not in special_ids)}")
print(f"byte pieces: {sum(1 for i in range(tokenizer.piece_size()) if tokenizer.is_byte(i))}")

print("\n--- segmentation (space-joined pieces, as the C# tokenizer returns them) ---")
for text in CASES:
    pieces = tokenizer.encode(text, out_type=str)
    print(f"{text!r} -> {' '.join(pieces)}")

print("\n--- word grouping: does the reference split on space before segmenting? ---")
for text in CASES:
    words = text.split(" ")
    grouped = [" ".join(tokenizer.encode(w, out_type=str)) for w in words]
    whole = " ".join(tokenizer.encode(text, out_type=str))
    print(f"{'MATCH' if ' '.join(grouped) == whole else 'DIFFER'}: {text!r}")
    if ' '.join(grouped) != whole:
        print(f"  per-word: {' '.join(grouped)}")
        print(f"  whole:    {whole}")

print("\n--- normalization: the reference applies a precompiled rule table, so it is NOT just "
      "space-collapse + trim. This is the divergence the C# tokenizer must handle. ---")
for text in CASES:
    print(f"{text!r} -> {tokenizer.normalize(text)!r}")

print("\n--- parity harness: the C# rules (space-collapse + trim, per-word trie DP, ties to earliest "
      "vocab order) vs the reference ---")

def read_pieces(buf):
    pieces = []
    for field, wire, value in read_fields(buf):
        if field != 1 or wire != 2:
            continue
        entry = {f: v for f, w, v in read_fields(value)}
        pieces.append((entry.get(1, b"").decode("utf-8"), entry.get(2, 0.0), entry.get(3, NORMAL)))
    return pieces


def piece_type(index, piece, declared):
    """The type field is sparse, so fall back to the Python classification for entries that omit it."""
    if declared is not None:
        return declared
    return CONTROL if tokenizer.is_control(index) else UNKNOWN if tokenizer.is_unknown(index) else BYTE if tokenizer.is_byte(index) else NORMAL


PIECES = read_pieces(open(MODEL, "rb").read())
UNK_ID = next(i for i, p in enumerate(PIECES) if p[2] == UNKNOWN)
WORD_START = "\u2581"

# The trie holds normal pieces only; byte pieces are single-byte candidates reached through the byte
# table, and special pieces can never match input text.
SPECIAL = {"<unk>", "<s>", "</s>", "<pad>"}
trie = {}
byte_piece_ids = {}
for i, (piece, score, ptype) in enumerate(PIECES):
    if not piece or piece in SPECIAL:
        continue
    if ptype == BYTE:
        byte_piece_ids.setdefault(int(piece[3:5], 16), i)
        continue
    trie.setdefault(piece, i)


def csharp_normalize(text):
    out = []
    prev_space = False
    for ch in text:
        if ch == " ":
            if not prev_space:
                out.append(ch)
            prev_space = True
        else:
            out.append(ch)
            prev_space = False
    return "".join(out).strip(" ")


def segment(word):
    """Max-score segmentation over the piece trie, ties to the piece earliest in vocab order."""
    segment_bytes = (WORD_START + word).encode("utf-8")
    n = len(segment_bytes)
    best = [0.0] * (n + 1)
    choice = [-1] * n
    for i in range(n - 1, -1, -1):
        best_score = float("-inf")
        best_id = -1
        for j in range(i, n):
            prefix = segment_bytes[i:j + 1]
            try:
                key = prefix.decode("utf-8")
            except UnicodeDecodeError:
                continue
            if key not in trie:
                continue
            pid = trie[key]
            total = PIECES[pid][1] + best[j + 1]
            if total > best_score:
                best_score = total
                best_id = pid
        if best_id < 0:
            byte_id = byte_piece_ids.get(segment_bytes[i], UNK_ID)
            best_score = PIECES[byte_id][1] + best[i + 1] if byte_id != UNK_ID else 0.0 + best[i + 1]
            best_id = byte_id
        best[i] = best_score
        choice[i] = best_id
    pieces = []
    i = 0
    while i < n:
        pid = choice[i]
        if pid == UNK_ID:
            while i < n and choice[i] == UNK_ID:
                i += 1
        else:
            i += len(PIECES[pid][0].encode("utf-8"))
        pieces.append(PIECES[pid][0])
    return pieces


matches = 0
differs = []
for text in CASES:
    reference = " ".join(tokenizer.encode(text, out_type=str))
    mine = " ".join(" ".join(segment(w)) for w in csharp_normalize(text).split(" ") if w)
    if reference == mine:
        matches += 1
    else:
        differs.append((text, reference, mine))

print(f"{matches}/{len(CASES)} match")
for text, reference, mine in differs:
    print(f"DIFFER {text!r}")
    print(f"  reference: {reference}")
    print(f"  csharp:    {mine}")
    words = text.split(" ")
    grouped = [" ".join(tokenizer.encode(w, out_type=str)) for w in words]
    whole = " ".join(tokenizer.encode(text, out_type=str))
    print(f"{'MATCH' if ' '.join(grouped) == whole else 'DIFFER'}: {text!r}")
    if ' '.join(grouped) != whole:
        print(f"  per-word: {' '.join(grouped)}")
        print(f"  whole:    {whole}")
