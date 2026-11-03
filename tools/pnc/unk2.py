import sentencepiece as spm
sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
for s in ["\x00", "a\x00b", "\u00e9", "q"]:
    print(repr(s), sp.encode(s, out_type=str), sp.encode(s, out_type=int))
