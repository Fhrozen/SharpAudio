"""Check what the reference does with a leaf value that points past the replacement block.

The reference validates the trie against the block size, so an out-of-range value is rejected at load;
the in-range value below is the control that proves the script itself works.
"""
import os, struct, tempfile
import sentencepiece as spm

def build(units, block):
    blob = struct.pack("<I", len(units) * 4) + b"".join(struct.pack("<I", u) for u in units) + block
    def wvarint(out, value):
        while True:
            b = value & 0x7F
            value >>= 7
            if value:
                out.append(b | 0x80)
            else:
                out.append(b)
                return
    spec = bytearray()
    wvarint(spec, (1 << 3) | 2)
    name = b"handbuilt"
    wvarint(spec, len(name)); spec += name
    wvarint(spec, (2 << 3) | 2)
    wvarint(spec, len(blob)); spec += blob
    model = bytearray()
    wvarint(model, (3 << 3) | 2)
    wvarint(model, len(spec)); model += spec
    return bytes(model)

units = [0] * 256
units[0] = (1 << 10) | 0x61
units[96] = (1 << 10) | (1 << 8) | 0x61
units[97] = 0x80000000 | 2

path = os.path.join(tempfile.mkdtemp(), "model.model")
open(path, "wb").write(build(units, b"\x00A\x00"))
norm = spm.SentencePieceNormalizer(model_file=path)
print("in-range value loads, normalize('ay') ->", repr(norm.normalize("ay")))
