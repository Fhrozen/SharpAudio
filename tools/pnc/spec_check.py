"""Print the raw normalizer spec bytes and compare sp.normalize() to the tokenizer.json table.

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/spec_check.py
"""

import base64
import json
import struct

import sentencepiece as spm

data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()


def read_varint(b, p):
    result = 0
    shift = 0
    while p < len(b):
        x = b[p]
        p += 1
        result |= (x & 0x7F) << shift
        if not (x & 0x80):
            break
        shift += 7
    return result, p


def fields(msg):
    p = 0
    while p < len(msg):
        key, p = read_varint(msg, p)
        wt = key & 7
        if wt == 0:
            v, p = read_varint(msg, p)
            yield key >> 3, wt, v
        elif wt == 2:
            ln, p = read_varint(msg, p)
            yield key >> 3, wt, msg[p:p + ln]
            p += ln
        elif wt == 5:
            yield key >> 3, wt, struct.unpack_from("<I", msg, p)[0]
            p += 4
        else:
            raise SystemExit(f"wire type {wt}")


spec = next(v for f, wt, v in fields(data) if f == 2 and wt == 2)
print("spec fields:", [(f, wt, (len(v) if isinstance(v, bytes) else v)) for f, wt, v in fields(spec)])

sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
print("sp.normalize('ＡＢＣ'):", repr(sp.normalize("ＡＢＣ")))
print("sp.normalize('hello world'):", repr(sp.normalize("hello world")))
print("sp.normalize('a\tb'):", repr(sp.normalize("a\tb")))

d = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
cm = base64.b64decode(d["normalizer"]["precompiled_charsmap"])
print("tokenizer.json charsmap size:", len(cm))
