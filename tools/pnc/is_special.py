import sentencepiece as spm
sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
for name in ["<s>", "<pad>", "</s>", "<unk>", "<mask>"]:
    i = sp.piece_to_id(name)
    print(name, i, "is_special", sp.is_special(i), "is_control", sp.is_control(i), "is_unknown", sp.is_unknown(i), "is_byte", sp.is_byte(i))
print("encode x<mask>y:", sp.encode("x<mask>y", out_type=str))
print("encode a<b>:", sp.encode("a<b>", out_type=str))
