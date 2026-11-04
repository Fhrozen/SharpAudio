import numpy as np
import sys
sys.path.insert(0, "/spike/tools")
from mel_reference import filterbank, SR, NFFT, NMELS, hz2mel, mel2hz

freqs = np.arange(NFFT // 2 + 1) * (SR / 2.0) / (NFFT // 2)
mel_min, mel_max = hz2mel(0.0), hz2mel(SR / 2.0)
mel_hz = np.array([mel2hz(mel_min + (mel_max - mel_min) * i / (NMELS + 1)) for i in range(NMELS + 2)])
fdiff = np.diff(mel_hz)

# C# style: cast to float32 first, then multiply in float32
A = np.zeros((NMELS, NFFT // 2 + 1), dtype=np.float32)
for m in range(NMELS):
    lower = (mel_hz[m] - freqs) * -1.0 / fdiff[m]
    upper = (mel_hz[m + 2] - freqs) / fdiff[m + 1]
    A[m] = np.maximum(0, np.minimum(lower, upper)).astype(np.float32)
    enorm32 = np.float32(2.0 / (mel_hz[m + 2] - mel_hz[m]))
    A[m] = (A[m] * enorm32).astype(np.float32)

B = filterbank()
print("float32-multiply vs float64-then-cast max diff", float(np.abs(A - B).max()))
nz = np.nonzero(np.abs(A - B).max(axis=1))[0]
print("rows differing", len(nz), nz[:5])
