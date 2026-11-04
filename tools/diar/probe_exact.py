import hashlib
import numpy as np
import sys
sys.path.insert(0, "/spike/tools")
import mel_reference as R

# mirror C# exactly: float32 filterbank rows multiplied by a float32 enorm
def fb_csharp():
    freqs = np.arange(R.NFFT // 2 + 1) * (R.SR / 2.0) / (R.NFFT // 2)
    mel_min, mel_max = R.hz2mel(0.0), R.hz2mel(R.SR / 2.0)
    mel_hz = np.array([R.mel2hz(mel_min + (mel_max - mel_min) * i / (R.NMELS + 1)) for i in range(R.NMELS + 2)])
    fdiff = np.diff(mel_hz)
    w = np.zeros((R.NMELS, R.NFFT // 2 + 1), dtype=np.float32)
    for m in range(R.NMELS):
        lower = (mel_hz[m] - freqs) * -1.0 / fdiff[m]
        upper = (mel_hz[m + 2] - freqs) / fdiff[m + 1]
        enorm = np.float32(2.0 / (mel_hz[m + 2] - mel_hz[m]))
        w[m] = (np.maximum(0, np.minimum(lower, upper)).astype(np.float32) * enorm).astype(np.float32)
    return w

print("csharp-style filterbank vs reference", float(np.abs(fb_csharp() - R.filterbank()).max()))
print("csharp filterbank checksum", R.checksum(fb_csharp()), R.stats(fb_csharp()))

x = R.ramp(6400)
print("sortformer", R.checksum(R.mel_frames(x, False)), R.stats(R.mel_frames(x, False)))
print("nemotron", R.checksum(R.mel_frames(x, True)), R.stats(R.mel_frames(x, True)))
