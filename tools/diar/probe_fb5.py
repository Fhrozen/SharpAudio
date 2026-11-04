# Which rounding point does the C# filterbank use? Compare checksums of variants.
import hashlib
import numpy as np
from mel_reference import SR, NFFT, NMELS, hz2mel, mel2hz


def checksum(values):
    return hashlib.sha256(np.asarray(values, dtype=np.float32).ravel().tobytes()).hexdigest()[:16]


n_freqs = NFFT // 2 + 1
freqs = np.arange(n_freqs) * (SR / 2.0) / (n_freqs - 1)
mel_min, mel_max = hz2mel(0.0), hz2mel(SR / 2.0)
mel_hz = np.array([mel2hz(mel_min + (mel_max - mel_min) * i / (NMELS + 1)) for i in range(NMELS + 2)])
fdiff = np.diff(mel_hz)

variants = {
    "f32 triangle * f32 enorm": np.zeros((NMELS, n_freqs), dtype=np.float32),
    "f64 all then cast": np.zeros((NMELS, n_freqs), dtype=np.float32),
    "f32 triangle * f64 enorm cast": np.zeros((NMELS, n_freqs), dtype=np.float32),
}

for m in range(NMELS):
    lower = (mel_hz[m] - freqs) * -1.0 / fdiff[m]
    upper = (mel_hz[m + 2] - freqs) / fdiff[m + 1]
    tri = np.maximum(0, np.minimum(lower, upper))
    enorm = 2.0 / (mel_hz[m + 2] - mel_hz[m])
    variants["f32 triangle * f32 enorm"][m] = (tri.astype(np.float32) * np.float32(enorm)).astype(np.float32)
    variants["f64 all then cast"][m] = (tri * enorm).astype(np.float32)
    variants["f32 triangle * f64 enorm cast"][m] = (tri.astype(np.float32) * np.float32(enorm)).astype(np.float32)

for name, fb in variants.items():
    print(name, checksum(fb))

# C# reported 254971941fad02cc; find the first row where f32-triangle differs from f64.
a = variants["f32 triangle * f32 enorm"]
b = variants["f64 all then cast"]
diff = np.nonzero(np.abs(a - b) > 0)[0]
print("rows differ:", len(diff), diff[:5])
m = int(diff[0])
k = int(np.nonzero(np.abs(a[m] - b[m]) > 0)[0][0])
print("first diff row", m, "col", k, a[m][k], b[m][k])
print("enorm f64", repr(2.0 / (mel_hz[m + 2] - mel_hz[m])), "f32", repr(np.float32(2.0 / (mel_hz[m + 2] - mel_hz[m]))))
print("tri f64", repr(float(tri_vals := np.maximum(0, np.minimum((mel_hz[m] - freqs[k]) * -1.0 / fdiff[m], (mel_hz[m + 2] - freqs[k]) / fdiff[m + 1])))))
