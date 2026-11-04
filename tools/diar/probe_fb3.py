import numpy as np
import librosa

SR = 16000
mf = librosa.filters.mel_frequencies(n_mels=130, fmin=0.0, fmax=SR / 2.0)
print("head", np.round(mf[:4], 6), "tail", np.round(mf[-4:], 6))
print("hz_to_mel(8000)", librosa.hz_to_mel(8000.0), "hz_to_mel(1000)", librosa.hz_to_mel(1000.0))
print("mel_to_hz(45.2456)", librosa.mel_to_hz(45.2456))
print("spacing", mf[1] - mf[0], "total", mf[-1] - mf[0])
