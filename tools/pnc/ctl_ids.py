import sentencepiece as spm
sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
s = "a" + chr(0) + "b"
print("str:", sp.encode(s, out_type=str))
print("int:", sp.encode(s, out_type=int))
print("normalized:", repr(spm.SentencePieceNormalizer(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model").normalize(s)))
print("byte_fallback:", sp.byte_fallback(), "vocab_type:", sp.vocab_type())
