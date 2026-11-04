# Records NeMo mel frontend frame-count / padding semantics for the C# port.
import inspect
from nemo.collections.asr.parts.preprocessing.features import FilterbankFeatures

import inspect
import numpy as np
import soundfile as sf
import torch
from nemo.collections.asr.parts.preprocessing.features import FilterbankFeatures

print(inspect.getsource(FilterbankFeatures.get_seq_len))

pp = FilterbankFeatures(
    sample_rate=16000, n_window_size=320, n_window_stride=160, window="hann",
    normalize="NA", n_fft=512, preemph=0.97, nfilt=128, lowfreq=0, highfreq=None,
    log=True, log_zero_guard_type="add", log_zero_guard_value=2**-24, dither=0.0,
    pad_to=16, frame_splicing=1, exact_pad=False, mag_power=2.0, mel_norm="slaney",
)

audio, sr = sf.read("/spike/out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav")
if len(audio) != 960000:
    audio = np.pad(audio, (0, 960000 - len(audio)))
x = torch.from_numpy(audio.astype(np.float32)).unsqueeze(0)
length = torch.tensor([x.shape[1]], dtype=torch.long)
out, sl = pp(input_signal=x, length=length)
print("audio samples", x.shape[1], "mel frames", out.shape[2], "seq_len", int(sl.max()))
print("get_seq_len", int(pp.get_seq_len(length).max()))
print("win", pp.win_length, "hop", pp.hop_length, "n_fft", pp.n_fft, "nfilt", pp.nfilt)
print("window symmetric?", torch.allclose(pp.window, torch.hann_window(pp.win_length, periodic=False)))
print("formula floor(n/hop)", x.shape[1] // pp.hop_length)
print("formula floor((n+n_fft-win)/hop)+1", (x.shape[1] + pp.n_fft - pp.win_length) // pp.hop_length + 1)
