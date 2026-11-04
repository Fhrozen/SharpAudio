# Compare NeMo's preprocessor mel for the fixture against the pure-numpy reference.
import hashlib
import sys

import numpy as np
import soundfile as sf
import torch

sys.path.insert(0, "/spike/tools/diar")
from mel_reference import filterbank, hann, mel_frames, checksum

NEMO = "/cache/diar-checkpoint/sortformer_v2.nemo"
WAV = "/spike/out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav"

model = SortformerEncLabelModel = None
from nemo.collections.asr.models import SortformerEncLabelModel

model = SortformerEncLabelModel.restore_from(NEMO, map_location="cpu")
model.eval()

x, sr = sf.read(WAV, dtype="float32")
xp = x * (1.0 / (x.max() + 1e-3))
t = torch.from_numpy(xp).unsqueeze(0)
length = torch.tensor([len(x)], dtype=torch.long)
features, flen = model.preprocessor(input_signal=t, length=length)
nemo = features[0].numpy()
print("nemo", nemo.shape, "len", int(flen[0]))
print("nemo checksum", checksum(nemo))

ref = mel_frames(xp, center_window=False)
print("ref", ref.shape, "checksum", checksum(ref))
print("max abs diff", float(np.abs(nemo - ref.T).max()))

pp = model.preprocessor
print("cfg pre_emphasis", getattr(pp, "pre_emphasis", None))
print("cfg", {k: v for k, v in pp._cfg.items() if k in ("normalize", "n_fft", "win_length", "hop_length", "features", "dither", "pre_emphasis", "mel_scale", "mel_norm", "fmin", "fmax", "center", "exact_pad")})
print("training", pp.training, "dither", getattr(pp, "dither", None))
