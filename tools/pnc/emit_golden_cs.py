import json

records = json.load(open("/tmp/word_groups.json"))

def esc(s):
    out = []
    for ch in s:
        cp = ord(ch)
        if ch == '"':
            out.append('\\"')
        elif ch == "\\":
            out.append("\\\\")
        elif ch == "\t":
            out.append("\\t")
        elif cp < 0x20:
            out.append("\\u%04x" % cp)
        elif cp < 0x80:
            out.append(ch)
        else:
            out.append("\\u%04x" % cp)
    return "".join(out)

for r in records:
    words = " ".join(esc(w) for w in r["words"])
    groups = " ".join(esc(g) for g in r["groups"])
    print('        ("%s", "%s", "%s"),' % (esc(r["text"]), words, groups))
