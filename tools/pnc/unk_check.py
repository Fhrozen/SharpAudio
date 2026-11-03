import sentencepiece as spm
sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
print("encode q:", sp.encode("q", out_type=str))
print("encode q int:", sp.encode("q", out_type=int))
print("encode \x00:", sp.encode("a\x00b", out_type=str))
