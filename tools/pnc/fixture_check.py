"""Decompile the fixture blob with the algorithm the C# implements and compare to the reference."""

import base64
import struct

import sentencepiece as spm

B64 = ("AAQAAACEAAAgDQAAAQAAgAMAAIAFAACAZA0AAAAAAIAIAACAgwwDAMKoAgCpBQAACgAAgICkAgCoPQAA"
       "DwAAAA4AAAARAAAAEAAAABMAAAASAAAAFQAAABQAAAAXAAAAFgAAABkAAAAYAAAAGwAAABoAAAAdAAAA"
       "HAAAAB8AAAAeAAAAIQAAACAAAAAjAAAAIgAAACUAAAAkAAAAJwAAACYAAAApAAAAKAAAACsAAAAqAAAA"
       "LQAAACwAAAAvAAAALgAAADEAAAAwAAAAMwAAADIAAAA1AAAANAAAADcAAAA2AAAAOQAAADgAAAA7AAAA"
       "OgAAAD0AAAA8AAAAPwAAAD4AAABhDQEAQAAAAGOMAABCAAAARQAAAEQAAABHAAAARgAAAEkAAABIAAAA"
       "SwAAAEoAAABNAAAATAAAAE8AAABOAAAAUQAAAFAAAABTAAAAUgAAAFUAAABUAAAAVwAAAFYAAABZAAAA"
       "WAAAAFsAAAB6cQEAXQAAAFwAAABfAAAAXgAAAGEAAABilQEAYwAAAGIAAABlAAAAZAAAAGcAAABmAAAA"
       "aQAAAGgAAABrAAAAagAAAG0AAABsAAAAbwAAAG4AAABxAAAAcAAAAHMAAAByAAAAdQAAAHQAAAB3AAAA"
       "dgAAAHkAAAB4AAAAewAAAHoAAAB9AAAAfAAAAH8AAAB+AAAAgQAAAIAAAACDAAAAggAAAIUAAACEAAAA"
       "hwAAAIYAAACJAAAAiAAAAIsAAACKAAAAjQAAAIwAAACPAAAAjgAAAJEAAACQAAAAkwAAAJIAAACVAAAA"
       "lAAAAJcAAACWAAAAmQAAAJgAAACbAAAAmgAAAJ0AAACcAAAAnwAAAJ4AAAChAAAAoAAAAKMAAACiAAAA"
       "pQAAAKQAAACnAAAApgAAAKkAAACoAAAAqwAAAKoAAACtAAAArAAAAK8AAACuAAAAsQAAALAAAACzAAAA"
       "sgAAALUAAAC0AAAAtwAAALYAAAC5AAAAuAAAALsAAAC6AAAAvQAAALwAAAC/AAAAvgAAAMEAAADAAAAA"
       "wwAAAOI8AQDFAAAAxAAAAMcAAADGAAAAyQAAAMgAAADLAAAAygAAAM0AAADMAAAAzwAAAM4AAADRAAAA"
       "0AAAANMAAADSAAAA1QAAANQAAADXAAAA1gAAANkAAADYAAAA2wAAANoAAADdAAAA3AAAAN8AAADeAAAA"
       "4QAAAOAAAADDpAEA4gAAAOUAAADkAAAA5wAAAOYAAADpAAAA6AAAAOsAAADqAAAA7QAAAOwAAADvAAAA"
       "7gAAAPEAAADwAAAA8wAAAPIAAAD1AAAA9AAAAPcAAAD2AAAA+QAAAPgAAAD7AAAA+gAAAP0AAAD8AAAA"
       "/wAAAP4AAAAAIABBAFhZAFoAZQA=")

cm = base64.b64decode(B64)
n = struct.unpack_from("<I", cm, 0)[0]
units = [struct.unpack_from("<I", cm, 4 + i * 4)[0] for i in range(n // 4)]
block = cm[4 + n:]
FLAG = 0x80000000
VM = (1 << 31) - 1


def off(u):
    b = u >> 10
    return b << 8 if (u & (1 << 9)) else b


def longest(key):
    node = 0
    best_len, best_val = 0, None
    for i in range(len(key)):
        node ^= off(units[node]) ^ key[i]
        if node >= len(units):
            break
        u = units[node]
        if (u & 0xFF) != key[i]:
            break
        if (u >> 8) & 1:
            lp = node ^ off(u)
            if lp < len(units) and units[lp] & FLAG:
                best_len, best_val = i + 1, units[lp] & VM
    return best_len, best_val


def char_len(b, i):
    first = b[i]
    return 1 if first < 0xC0 else (2 if first < 0xE0 else (3 if first < 0xF0 else 4))


def normalize(s):
    out = [" "]
    b = s.encode()
    i = 0
    while i < len(b):
        ln, val = longest(b[i:])
        if ln == 0:
            ln = char_len(b, i)
            out.append(b[i:i + ln].decode("utf-8", "replace"))
        else:
            end = block.find(b"\x00", val)
            out.append(block[val:end].decode("utf-8"))
        i += ln
    text = "".join(out)
    words = [w for w in text.split(" ") if w]
    return "\u2581" + "\u2581".join(words)


norm = spm.SentencePieceNormalizer(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
norm.load_from_serialized_proto(open("/tmp/tiny.model", "rb").read()) if False else None

probes = ["xay", "xzy", "xab y", "xcdy", "xéy", "x y", "x(y", "xayb", "xqy"]
print("probe | mine")
for p in probes:
    print(f"{p!r} -> {normalize(p)!r}")
