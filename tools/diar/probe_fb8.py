import hashlib
import numpy as np
from mel_reference import SR, NFFT, NMELS, hz2mel, mel2hz

TARGET = "254971941fad02cc"
n_freqs = NFFT // 2 + 1
freqs = np.arange(n_freqs) * (SR / 2.0) / (n_freqs - 1)
mel_min, mel_max = hz2mel(0.0), hz2mel(SR / 2.0)
pts = np.array([mel_min + (mel_max - mel_min) * i / (NMELS + 1) for i in range(NMELS + 2)])
mel_hz = np.array([mel2hz(p) for p in pts])
fdiff = np.diff(mel_hz)

def checksum(fb):
    return hashlib.sha256(np.asarray(fb, dtype=np.float32).ravel().tobytes()).hexdigest()[:16]

# C# float*float on the CLR stack is done in double then rounded back to float.
fb = np.zeros((NMELS, n_freqs), dtype=np.float32)
for m in range(NMELS):
    lower = (mel_hz[m] - freqs) * -1.0 / fdiff[m]
    upper = (mel_hz[m + 2] - freqs) / fdiff[m + 1]
    tri = np.maximum(0, np.minimum(lower, upper)).astype(np.float32)
    enorm = np.float32(2.0 / (mel_hz[m + 2] - mel_hz[m]))
    fb[m] = np.float32(np.float64(tri) * np.float64(enorm))
print("double-product variant", checksum(fb), "MATCH" if checksum(fb) == TARGET else "")
