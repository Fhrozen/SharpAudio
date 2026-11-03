"""Verify that leftmost-longest matching over the trie embedded in sp.model reproduces
sp.normalize() exactly on a corpus, including multi-char keys (composition).

Run: docker run --rm -v "$PWD/tools:/tools" -v "$PWD/out_refs:/refs" sharpaudio-spike /tools/pnc/verify_trie.py
"""

import struct

import sentencepiece as spm

data = open("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model", "rb").read()


def read_varint(b, p):
    r = 0
    s = 0
    while p < len(b):
        x = b[p]
        p += 1
        r |= (x & 0x7F) << s
        if not (x & 0x80):
            break
        s += 7
    return r, p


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


spec = next(v for f, wt, v in fields(data) if f == 3 and wt == 2)
name = None
cm = None
for sf, swt, sv in fields(spec):
    if sf == 1 and swt == 2:
        name = sv.decode()
    if sf == 2 and swt == 2:
        cm = sv
print("rule name:", name, "charsmap bytes:", len(cm))

n = struct.unpack_from("<I", cm, 0)[0]
raw = cm[4:4 + n]
block = cm[4 + n:]
units = [struct.unpack_from("<I", raw, i * 4)[0] for i in range(n // 4)]
FLAG = 0x80000000
VALUE_MASK = (1 << 31) - 1
MARKER = "\u2581"


def offset(u):
    base = u >> 10
    return base << 8 if (u & (1 << 9)) else base


def longest_prefix(key_bytes):
    node = 0
    best_len = 0
    best_val = None
    for i in range(len(key_bytes)):
        node ^= offset(units[node]) ^ key_bytes[i]
        if node >= len(units):
            break
        u = units[node]
        if (u & 0xFF) != key_bytes[i]:
            break
        if (u >> 8) & 1:
            leaf_pos = node ^ offset(u)
            if leaf_pos >= len(units):
                break
            leaf = units[leaf_pos]
            if leaf & FLAG:
                best_len, best_val = i + 1, leaf & VALUE_MASK
    return best_len, best_val


def char_len(b, i):
    first = b[i]
    if first < 0x80:
        return 1
    if first < 0xC0:
        return 1
    if first < 0xE0:
        return 2
    if first < 0xF0:
        return 3
    return 4


def normalize(s):
    # add_dummy_prefix + remove_extra_whitespaces + escape_whitespaces: every run of
    # whitespace becomes one marker, leading run yields the initial marker, trailing run is dropped.
    pieces = []
    b = s.encode()
    i = 0
    while i < len(b):
        ln, val = longest_prefix(b[i:])
        if ln == 0:
            ln = char_len(b, i)
            piece = b[i:i + ln].decode("utf-8", "replace")
        else:
            end = block.find(b"\x00", val)
            piece = block[val:end].decode("utf-8")
        pieces.append(piece)
        i += ln
    text = "".join(pieces)
    words = [w for w in text.split(" ") if w]
    return MARKER + MARKER.join(words)


sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")

corpus = [
    "Hello, world!", "  ＡＢＣ  ", "㈱", "グーグル", "a‮b", "a‏b", "a\u061cb",
    "café", "hello\tworld", "a b", "a b", "a\u2028b", "a\u2029b", "a\u200b b",
    "a|b", "a｜b", "a\u2581b", "a\uFFFDb", "a\x00b", "a\x01b", "ｆｕｌｌ",
    "a\u0300b", "é", "a¨b", "a´b", "a¸b", "aˆb", "aˇb", "aˉb", "aˊb", "aˋb",
    "aˍb", "a〾b", "a︽b", "a﹩b", "aﹴb", "aﹷb", "aﹾb", "aﹿb", "aꓤb", "aꧨb",
    "aﷺb", "aﷻb", "a～b", "a⁄b", "a⑋b", "aｐb", "a𝟽b", "a𐒠b",
    "İstanbul", "ǅ", "ǆ", "ﬀ", "ﬃ", "½", "①", "Ⅻ", "㍿", "㎏",
    "Ω", "Å", "ﬁ", "ﬂ", "ﬂﬁ", "ﬄ", "ﬅ", "ﬆ", "ﬗ", "ℓ", "№", "℡",
    "㏂", "㏘", "™", "℠", "ⅵ", "ⅶ", "ⅷ", "ⅸ", "ⅺ", "ⅻ",
]
corpus += [f"a{chr(cp)}b" for cp in range(1, 0x110000) if not (0xD800 <= cp <= 0xDFFF)]

mismatch = 0
checked = 0
for s in corpus:
    checked += 1
    api = sp.normalize(s)
    if normalize(s) != api:
        mismatch += 1
        if mismatch <= 10:
            print(f"  mismatch {s!r}: mine={normalize(s)!r} api={api!r}")
print(f"checked {checked} strings, mismatches: {mismatch}")
