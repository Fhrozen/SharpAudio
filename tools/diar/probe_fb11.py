import hashlib
import numpy as np
from mel_reference import SR, NFFT, NMELS, hz2mel, mel2hz, filterbank

n_freqs = NFFT // 2 + 1
fb_csharp = np.array([np.array([np.float32(v) for v in line.split()]) for line in open("/spike/fb.txt")], dtype=np.float32)
print("rows", fb_csharp.shape)
print("csharp checksum", hashlib.sha256(fb_csharp.ravel().tobytes()).hexdigest()[:16])

ref = filterbank()
print("reference checksum", hashlib.sha256(ref.ravel().tobytes()).hexdigest()[:16])

diff = np.nonzero(ref != fb_csharp)
print("differing cells", len(diff[0]))
if len(diff[0]):
    m, k = int(diff[0][0]), int(diff[1][0])
    print("first diff row", m, "col", k, "ref", ref[m][k], "csharp", fb_csharp[m][k])
    freqs = np.arange(n_freqs) * (SR / 2.0) / (n_freqs - 1)
    mel_min, mel_max = hz2mel(0.0), hz2mel(SR / 2.0)
    pts = np.array([mel_min + (mel_max - mel_min) * i / (NMELS + 1) for i in range(NMELS + 2)])
    mel_hz = np.array([mel2hz(p) for p in pts])
    fdiff = np.diff(mel_hz)
    lower = (mel_hz[m] - freqs[k]) * -1.0 / fdiff[m]
    upper = (mel_hz[m + 2] - freqs[k]) / fdiff[m + 1]
    tri = max(0.0, min(lower, upper))
    enorm = 2.0 / (mel_hz[m + 2] - mel_hz[m])
    print("tri f64", repr(tri), "f32", repr(np.float32(tri)))
    print("enorm f64", repr(enorm), "f32", repr(np.float32(enorm)))
    print("f32*f32", repr(np.float32(np.float32(tri) * np.float32(enorm))))
    print("f32tri times f64enorm cast", repr(np.float32(np.float64(np.float32(tri)) * np.float64(enorm))))
