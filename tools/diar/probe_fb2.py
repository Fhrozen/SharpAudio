import numpy as np
import librosa

SR, NFFT, NMELS = 16000, 512, 128
mel_f = librosa.filters.mel_frequencies(n_mels=NMELS + 2, fmin=0.0, fmax=SR / 2.0)
print("mel_f len", len(mel_f), "head", np.round(mel_f[:4], 6))
fb = librosa.filters.mel(sr=SR, n_fft=NFFT, n_mels=NMELS, fmin=0.0, fmax=SR / 2.0, norm="slaney")
freqs = np.arange(NFFT // 2 + 1) * (SR / 2.0) / (NFFT // 2)
fdiff = np.diff(mel_f)
ramps = np.subtract.outer(mel_f, freqs)
w = np.zeros((NMELS, NFFT // 2 + 1), dtype=np.float32)
for m in range(NMELS):
    lower = -ramps[m] / fdiff[m]
    upper = ramps[m + 2] / fdiff[m + 1]
    w[m] = np.maximum(0, np.minimum(lower, upper))
enorm = 2.0 / (mel_f[2:NMELS + 2] - mel_f[:NMELS])
w *= enorm[:, np.newaxis]
print("max diff", float(np.abs(fb - w).max()))
print("fdiff[0]", fdiff[0], "mel_f[0]", mel_f[0], "mel_f[1]", mel_f[1])
