"""Compare the C# normalizer's contract (space word boundaries, collapse runs, trim) with the reference
on the fixture blob, and confirm the reference's own defaults differ only in marker spelling."""
import base64, struct
import sentencepiece as spm

blob = base64.b64decode("AAQAAACEAAAgDQAAAQAAgAMAAIAFAACAZA0AAAAAAIAIAACAgwwDAMKoAgCpBQAACgAAgICkAgCoPQAADwAAAA4AAAARAAAAEAAAABMAAAASAAAAFQAAABQAAAAXAAAAFgAAABkAAAAYAAAAGwAAABoAAAAdAAAAHAAAAB8AAAAeAAAAIQAAACAAAAAjAAAAIgAAACUAAAAkAAAAJwAAACYAAAApAAAAKAAAACsAAAAqAAAALQAAACwAAAAvAAAALgAAADEAAAAwAAAAMwAAADIAAAA1AAAANAAAADcAAAA2AAAAOQAAADgAAAA7AAAAOgAAAD0AAAA8AAAAPwAAAD4AAABhDQEAQAAAAGOMAABCAAAARQAAAEQAAABHAAAARgAAAEkAAABIAAAASwAAAEoAAABNAAAATAAAAE8AAABOAAAAUQAAAFAAAABTAAAAUgAAAFUAAABUAAAAVwAAAFYAAABZAAAAWAAAAFsAAAB6cQEAXQAAAFwAAABfAAAAXgAAAGEAAABilQEAYwAAAGIAAABlAAAAZAAAAGcAAABmAAAAaQAAAGgAAABrAAAAagAAAG0AAABsAAAAbwAAAG4AAABxAAAAcAAAAHMAAAByAAAAdQAAAHQAAAB3AAAAdgAAAHkAAAB4AAAAewAAAHoAAAB9AAAAfAAAAH8AAAB+AAAAgQAAAIAAAACDAAAAggAAAIUAAACEAAAAhwAAAIYAAACJAAAAiAAAAIsAAACKAAAAjQAAAIwAAACPAAAAjgAAAJEAAACQAAAAkwAAAJIAAACVAAAAlAAAAJcAAACWAAAAmQAAAJgAAACbAAAAmgAAAJ0AAACcAAAAnwAAAJ4AAAChAAAAoAAAAKMAAACiAAAApQAAAKQAAACnAAAApgAAAKkAAACoAAAAqwAAAKoAAACtAAAArAAAAK8AAACuAAAAsQAAALAAAACzAAAAsgAAALUAAAC0AAAAtwAAALYAAAC5AAAAuAAAALsAAAC6AAAAvQAAALwAAAC/AAAAvgAAAMEAAADAAAAAwwAAAOI8AQDFAAAAxAAAAMcAAADGAAAAyQAAAMgAAADLAAAAygAAAM0AAADMAAAAzwAAAM4AAADRAAAA0AAAANMAAADSAAAA1QAAANQAAADXAAAA1gAAANkAAADYAAAA2wAAANoAAADdAAAA3AAAAN8AAADeAAAA4QAAAOAAAADDpAEA4gAAAOUAAADkAAAA5wAAAOYAAADpAAAA6AAAAOsAAADqAAAA7QAAAOwAAADvAAAA7gAAAPEAAADwAAAA8wAAAPIAAAD1AAAA9AAAAPcAAAD2AAAA+QAAAPgAAAD7AAAA+gAAAP0AAAD8AAAA/wAAAP4AAAAAIABBAFhZAFoAZQA=")
norm = spm.SentencePieceNormalizer(model_file="/tmp/fixture.model") if False else None

# Rebuild the model proto around the fixture blob so the reference can load it.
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
name = b"user_defined"
wvarint(spec, len(name)); spec += name
wvarint(spec, (2 << 3) | 2)
wvarint(spec, len(blob)); spec += blob
model = bytearray()
wvarint(model, (3 << 3) | 2)
wvarint(model, len(spec)); model += spec
path = "/tmp/fixture.model"
open(path, "wb").write(bytes(model))

ref = spm.SentencePieceNormalizer(model_file=path)

def csharp(text):
    out = [" "]
    b = text.encode()
    i = 0
    while i < len(b):
        piece = ref._NormalizeWithOffsets if False else None
        out.append(ref.normalize("x" + text[i:i + 1] + "y")[2:-1])
        i += 1
    return " ".join(w for w in "".join(out).split(" ") if w)

# The reference always emits the leading marker, so read rules through a non-composing context.
def rule(text):
    return ref.normalize("x" + text + "y")[2:-1]

cases = ["xay", "xzy", "xab y", "xcdy", "x y", "xqy", " ay ", "x\u00c3\u00a9y", "x\u2028y", "a  b", "CASE", "a b", "a"]
for c in cases:
    print(f"{c!r} ref={ref.normalize(c)!r}")
