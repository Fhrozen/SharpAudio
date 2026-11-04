# Step 11 gate probe: can Sortformer v2 be exported offline as mel -> (T,4) probs @ 80 ms?
import numpy as np
import soundfile as sf
import torch
from nemo.collections.asr.models import SortformerEncLabelModel

NEMO = "/cache/diar-checkpoint/sortformer_v2.nemo"
WAV = "/spike/out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav"

# The .nemo bundle carries its own model_config.yaml, which matches the installed NeMo.
model = SortformerEncLabelModel.restore_from(NEMO, map_location="cpu")
model.streaming_mode = False
model.eval()

print("export subnets:", model.list_export_subnets())
print("input_names:", model.input_names)
print("output_names:", model.output_names)
print("subsampling_factor:", model.encoder.subsampling_factor)
print("pos_emb_max_len:", model.encoder.pos_emb_max_len)
print("streaming_mode:", model.streaming_mode)
pp = model.preprocessor
ppc = pp._cfg
print("preprocessor normalize:", ppc.normalize, "dither:", ppc.dither, "window:", ppc.window)
print("window_size", ppc.window_size, "window_stride", ppc.window_stride, "features", ppc.features, "n_fft", ppc.n_fft)
print("hop_length", pp.hop_length, "win_length", pp.win_length)
print("mel_scale", ppc.get("mel_scale"), "mel_norm", ppc.get("mel_norm"), "fmin", ppc.get("fmin"), "fmax", ppc.get("fmax"))
print("preemph", ppc.get("preemph"), "log", ppc.get("log"), "log_zero_guard_type", ppc.get("log_zero_guard_type"), "log_zero_guard_value", ppc.get("log_zero_guard_value"))
print("frame_ms:", model.encoder.subsampling_factor * ppc.window_stride * 1000)

audio, sr = sf.read(WAV)
print("wav", sr, len(audio) / sr, "s")
x = torch.from_numpy(audio.astype(np.float32)).unsqueeze(0)
peak = float(x.max())
x = x * (1.0 / (peak + model.eps))
sig_len = torch.tensor([x.shape[1]], dtype=torch.long)
with torch.no_grad():
    preds = model.forward(x, sig_len)
print("preds", tuple(preds.shape), preds.dtype)
np.save("/cache/diar-checkpoint/probe_preds.npy", preds.numpy())
print("mean per speaker:", np.round(preds.numpy()[0].mean(axis=0), 4))
