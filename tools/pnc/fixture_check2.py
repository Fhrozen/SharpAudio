import base64, struct
import sentencepiece as spm
B64 = "AAQAAACEAAAgDQAAAQAAgAMAAIAFAACAZA0AAAAAAIAIAACAgwwDAMKoAgCpBQAACgAAgICkAgCoPQAADwAAAA4AAAARAAAAEAAAABMAAAASAAAAFQAAABQAAAAXAAAAFgAAABkAAAAYAAAAGwAAABoAAAAdAAAAHAAAAB8AAAAeAAAAIQAAACAAAAAjAAAAIgAAACUAAAAkAAAAJwAAACYAAAApAAAAKAAAACsAAAAqAAAALQAAACwAAAAvAAAALgAAADEAAAAwAAAAMwAAADIAAAA1AAAANAAAADcAAAA2AAAAOQAAADgAAAA7AAAAOgAAAD0AAAA8AAAAPwAAAD4AAABhDQEAQAAAAGOMAABCAAAARQAAAEQAAABHAAAARgAAAEkAAABIAAAASwAAAEoAAABNAAAATAAAAE8AAABOAAAAUQAAAFAAAABTAAAAUgAAAFUAAABUAAAAVwAAAFYAAABZAAAAWAAAAFsAAAB6cQEAXQAAAFwAAABfAAAAXgAAAGEAAABilQEAYwAAAGIAAABlAAAAZAAAAGcAAABmAAAAaQAAAGgAAABrAAAAagAAAG0AAABsAAAAbwAAAG4AAABxAAAAcAAAAHMAAAByAAAAdQAAAHQAAAB3AAAAdgAAAHkAAAB4AAAAewAAAHoAAAB9AAAAfAAAAH8AAAB+AAAAgQAAAIAAAACDAAAAggAAAIUAAACEAAAAhwAAAIYAAACJAAAAiAAAAIsAAACKAAAAjQAAAIwAAACPAAAAjgAAAJEAAACQAAAAkwAAAJIAAACVAAAAlAAAAJcAAACWAAAAmQAAAJgAAACbAAAAmgAAAJ0AAACcAAAAnwAAAJ4AAAChAAAAoAAAAKMAAACiAAAApQAAAKQAAACnAAAApgAAAKkAAACoAAAAqwAAAKoAAACtAAAArAAAAK8AAACuAAAAsQAAALAAAACzAAAAsgAAALUAAAC0AAAAtwAAALYAAAC5AAAAuAAAALsAAAC6AAAAvQAAALwAAAC/AAAAvgAAAMEAAADAAAAAwwAAAOI8AQDFAAAAxAAAAMcAAADGAAAAyQAAAMgAAADLAAAAygAAAM0AAADMAAAAzwAAAM4AAADRAAAA0AAAANMAAADSAAAA1QAAANQAAADXAAAA1gAAANkAAADYAAAA2wAAANoAAADdAAAA3AAAAN8AAADeAAAA4QAAAOAAAADDpAEA4gAAAOUAAADkAAAA5wAAAOYAAADpAAAA6AAAAOsAAADqAAAA7QAAAOwAAADvAAAA7gAAAPEAAADwAAAA8wAAAPIAAAD1AAAA9AAAAPcAAAD2AAAA+QAAAPgAAAD7AAAA+gAAAP0AAAD8AAAA/wAAAP4AAAAAIABBAFhZAFoAZQA="
blob = base64.b64decode(B64)
n = struct.unpack_from("<I", blob, 0)[0]
units = [struct.unpack_from("<I", blob, 4 + i * 4)[0] for i in range(n // 4)]
block = blob[4 + n:]
FLAG, MASK = 0x80000000, 0x7FFFFFFF
def off(u):
    b = u >> 10
    return b << 8 if (u & (1 << 9)) else b
def longest(b, start):
    node, best, val = 0, 0, -1
    for i in range(start, len(b)):
        node ^= off(units[node]) ^ b[i]
        if node >= len(units): break
        u = units[node]
        if (u & 0xFF) != b[i]: break
        if (u >> 8) & 1:
            leaf = units[node ^ off(u)]
            if leaf & FLAG:
                best, val = i - start + 1, leaf & MASK
    return best, val
def clen(c):
    return 1 if c < 0xC0 else (2 if c < 0xE0 else (3 if c < 0xF0 else 4))
def csharp(text):
    b = text.encode()
    out = [" "]
    i = 0
    while i < len(b):
        ln, val = longest(b, i)
        if ln == 0:
            ln = clen(b[i])
            out.append(b[i:i+ln].decode("utf-8", "replace"))
        else:
            end = block.find(b"\x00", val)
            out.append(block[val:end].decode("utf-8"))
        i += ln
    t = "".join(out)
    return " ".join(w for w in t.split(" ") if w)
def wvarint(o, v):
    while True:
        x = v & 0x7F
        v >>= 7
        if v: o.append(x | 0x80)
        else: o.append(x); return
spec = bytearray()
wvarint(spec, (1 << 3) | 2)
nm = b"user_defined"
wvarint(spec, len(nm)); spec += nm
wvarint(spec, (2 << 3) | 2)
wvarint(spec, len(blob)); spec += blob
model = bytearray()
wvarint(model, (3 << 3) | 2)
wvarint(model, len(spec)); model += spec
open("/tmp/fixture.model", "wb").write(bytes(model))
ref = spm.SentencePieceNormalizer(model_file="/tmp/fixture.model")
cases = ["xay","xzy","xab y","xcdy","x y","xqy"," ay ","x\u00c3\u00a9y","x\u2028y","a  b","CASE","a b","a","","a\tq","xäy","x😀y","xqy"]
bad = 0
for c in cases:
    mine, want = csharp(c), ref.normalize(c).strip()
    if mine != want: bad += 1
    print(f"{c!r} C#={mine!r} ref={want!r}{'  MISMATCH' if mine != want else ''}")
print("mismatches:", bad)
print("units:", len(units), "block:", len(block), "block bytes:", block)
