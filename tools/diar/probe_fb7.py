import hashlib
import numpy as np
from mel_reference import SR, NFFT, NMELS, hz2mel, mel2hz

TARGET = "254971941fad02cc"
n_freqs = NFFT // 2 + 1


def checksum(fb):
    return hashlib.sha256(np.asarray(fb, dtype=np.float32).ravel().tobytes()).hexdigest()[:16]


def build(freq_f32, mel_f32, tri_f32, enorm_f32, prod_f32):
    freqs = np.arange(n_freqs) * (SR / 2.0) / (n_freqs - 1)
    if freq_f32:
        freqs = freqs.astype(np.float32)
    mel_min, mel_max = hz2mel(0.0), hz2mel(SR / 2.0)
    pts = np.array([mel_min + (mel_max - mel_min) * i / (NMELS + 1) for i in range(NMELS + 2)])
    mel_hz = np.array([mel2hz(p) for p in pts])
    if mel_f32:
        mel_hz = mel_hz.astype(np.float32)
    fdiff = np.diff(mel_hz)
    fb = np.zeros((NMELS, n_freqs), dtype=np.float32)
    for m in range(NMELS):
        lower = (mel_hz[m] - freqs) * -1.0 / fdiff[m]
        upper = (mel_hz[m + 2] - freqs) / fdiff[m + 1]
        tri = np.maximum(0, np.minimum(lower, upper))
        if tri_f32:
            tri = tri.astype(np.float32)
        enorm = 2.0 / (mel_hz[m + 2] - mel_hz[m])
        if enorm_f32:
            enorm = np.float32(enorm)
        prod = tri * enorm
        fb[m] = prod.astype(np.float32) if prod_f32 else prod
    return fb


for freq_f32 in (False, True):
    for mel_f32 in (False, True):
        for tri_f32 in (False, True):
            for enorm_f32 in (False, True):
                for prod_f32 in (False, True):
                    c = checksum(build(freq_f32, mel_f32, tri_f32, enorm_f32, prod_f32))
                    if c == TARGET:
                        print("MATCH", freq_f32, mel_f32, tri_f32, enorm_f32, prod_f32, c)
print("done")
