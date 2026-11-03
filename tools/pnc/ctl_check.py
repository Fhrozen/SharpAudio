import json
import sentencepiece as spm
tok = json.load(open("/refs/xlm-roberta_punctuation_fullstop_truecase/tokenizer.json"))
vocab = tok["model"]["vocab"]
ctl = [k for k in vocab if len(k) == 1 and ord(k) < 0x20]
print("single control pieces:", [repr(k) for k in ctl])
sp = spm.SentencePieceProcessor(model_file="/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model")
print("NUL id:", sp.piece_to_id(chr(0)), "SOH id:", sp.piece_to_id(chr(1)))
print("encode NUL:", sp.encode("a" + chr(0) + "b", out_type=str))
print("encode SOH:", sp.encode("a" + chr(1) + "b", out_type=str))
