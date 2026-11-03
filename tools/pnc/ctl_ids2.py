import sentencepiece as spm
sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
print("id_to_piece(3):", repr(sp.id_to_piece(3)))
s = "a" + chr(0) + "b"
ids = sp.encode(s, out_type=int)
print("ids:", ids, [repr(sp.id_to_piece(i)) for i in ids])
print("pieces:", [repr(p) for p in sp.encode(s, out_type=str)])
