import sentencepiece as spm
sp = spm.SentencePieceProcessor()
sp.load("/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
for s in ["hello world", "  ABC  ", "a b", " a", "a ", "a\tb", "a b", "a b", "a b", "a  b", "a  b", "a|b", "a｜b", "a▁b", "a\x01b", "a\x00b", "café", "é", "a ̧b", "a¨b"]:
    print(repr(s), "->", repr(sp.normalize(s)))
