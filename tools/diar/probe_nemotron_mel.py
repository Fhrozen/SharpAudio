# Golden parity for the C# shared frontend's Nemotron convention, checked against the
# existing Python reference implementation the Nemotron path was validated against.
import hashlib
import numpy as np
import soundfile as sf
import sys

sys.path.insert(0, "/spike/tools")
from mel_reference import hann, filterbank, emphasize, fft, checksum, stats, SR, NFFT, HOP, WIN, NMELS, PREEMPH, LOG_GUARD

def nemotron_ref(x, cache_size, left_context):
    pad = NFFT // 2
    window = np.zeros(NFFT, dtype=np.float32)
    window[(NFFT - WIN) // 2:(NFFT - WIN) // 2 + WIN] = hann(WIN).astype(np.float32)
    fb = filterbank()
    x_full = np.concatenate([left_context, x])
    e = emphasize(x_full)
    xp = np.concatenate([e, np.zeros(pad)])
    frames = np.zeros((len(x) // HOP, NMELS), dtype=np.float32)
    for f in range(len(x) // HOP):
        seg = np.zeros(NFFT, dtype=np.float64)
        for i in range(NFFT):
            idx = f * HOP + i
            seg[i] = xp[idx] if idx < len(xp) else 0.0
        spec = fft((seg * window).astype(np.complex128))
        power = spec.real**2 + spec.imag**2
        frames[f] = np.log(fb @ power + LOG_GUARD).astype(np.float32)
    return frames

audio, sr = sf.read("/spike/out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav")
x = audio.astype(np.float32)
print("sr", sr, "samples", len(x))

cache_size = 9
cache = np.zeros((cache_size, NMELS), dtype=np.float32)
left = np.zeros(NFFT // 2, dtype=np.float32)
chunk_samples = 8960
rows = []
for start in range(0, len(x), chunk_samples):
    chunk = x[start:start + chunk_samples]
    if len(chunk) < chunk_samples:
        chunk = np.concatenate([chunk, np.zeros(chunk_samples - len(chunk), dtype=np.float32)])
    new = nemotron_ref(chunk, cache_size, left)
    rows.append(np.vstack([cache, new]))
    cache = new[-cache_size:] if len(new) >= cache_size else np.vstack([cache, new])[-cache_size:]
    left = chunk[-(NFFT // 2):]

full = np.vstack(rows)
print("full rows", full.shape)
print("checksum", checksum(full), stats(full))
print("first row checksum", checksum(full[:cache_size]), stats(full[:cache_size]))
