import numpy as np
import sys
sys.path.insert(0, "/spike/tools")
from mel_reference import filterbank, hann, ramp, checksum, stats, SR, NFFT, HOP, WIN, NMELS, PREEMPH, LOG_GUARD

# C# exact: float32 window, float32 sample*window, double product, float32 filterbank
def csharp_mel(x, center_window):
    pad = NFFT // 2
    win = np.zeros(NFFT, dtype=np.float32)
    off = (NFFT - WIN) // 2 if center_window else 0
    win[off:off + WIN] = hann(WIN)
    fb = filterbank()  # already float32, built in double then cast
    e = emphasize(np.concatenate([np.zeros(pad), x]))
    frames = np.zeros((len(x) // HOP, NMELS), dtype=np.float32)
    for f in range(len(x) // HOP):
        spec = np.zeros(NFFT // 2 + 1, dtype=np.complex128)
        buf = np.zeros(NFFT, dtype=np.complex128)
        for i in range(NFFT):
            idx = f * HOP + i
            s = e[idx] if idx < len(e) else 0.0
            buf[i] = complex(np.float32(s * win[i]), 0)
        # naive fft in double
        n = NFFT
        j = 0
        for i in range(1, n):
            bit = n >> 1
            while j & bit:
                j ^= bit; bit >>= 1
            j ^= bit
            if i < j: buf[i], buf[j] = buf[j], buf[i]
        L = 2
        while L <= n:
            ang = -2 * np.pi / L
            wl = complex(np.cos(ang), np.sin(ang))
            for st in range(0, n, L):
                w = 1 + 0j
                for i in range(L // 2):
                    u, v = buf[st + i], buf[st + i + L // 2] * w
                    buf[st + i], buf[st + i + L // 2] = u + v, u - v
                    w *= wl
            L <<= 1
        power = buf[: n // 2 + 1].real**2 + buf[: n // 2 + 1].imag**2
        for m in range(NMELS):
            sum_ = 0.0
            for k in range(NFFT // 2 + 1):
                sum_ += float(fb[m][k]) * float(power[k])
            frames[f][m] = np.float32(np.log(sum_ + LOG_GUARD))
    return frames

x = ramp(6400)
a = csharp_mel(x, False)
b = csharp_mel(x, True)
print("csharp-style sortformer", checksum(a), stats(a))
print("csharp-style nemotron", checksum(b), stats(b))
