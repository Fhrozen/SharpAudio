# Pure-numpy mel reference for the C# shared frontend (MelSpectrogramExtractor).
# Inputs are integer ramps so the C# test can reproduce them bit-for-bit; no audio fixture needed.
# Every dtype/rounding point mirrors the C# code: float32 window and filterbank, double accumulation,
# float32 only at the stored value, and SHA256 over raw float32 bytes (no rounding).
import hashlib
import numpy as np

SR, NFFT, HOP, WIN, NMELS = 16000, 512, 160, 400, 128
PREEMPH, LOG_GUARD = np.float32(0.97), 2.0**-24
FSP, MINLOGHZ = 200.0 / 3.0, 1000.0
MINLOGMEL, LOGSTEP = MINLOGHZ / FSP, np.log(6.4) / 27.0


def hann(length, periodic=False):
    n = length if periodic else length - 1
    return (0.5 - 0.5 * np.cos(2 * np.pi * np.arange(length) / n)).astype(np.float32)


def hz2mel(hz):
    return MINLOGMEL + np.log(max(hz, 1e-10) / MINLOGHZ) / LOGSTEP if hz >= MINLOGHZ else hz / FSP


def mel2hz(mel):
    return MINLOGHZ * np.exp(LOGSTEP * (mel - MINLOGMEL)) if mel >= MINLOGMEL else mel * FSP


def filterbank():
    n_freqs = NFFT // 2 + 1
    freqs = np.arange(n_freqs) * (SR / 2.0) / (n_freqs - 1)
    mel_min, mel_max = hz2mel(0.0), hz2mel(SR / 2.0)
    mel_hz = np.array([mel2hz(mel_min + (mel_max - mel_min) * i / (NMELS + 1)) for i in range(NMELS + 2)])
    fdiff = np.diff(mel_hz)
    weights = np.zeros((NMELS, n_freqs), dtype=np.float32)
    for m in range(NMELS):
        lower = (mel_hz[m] - freqs) * -1.0 / fdiff[m]
        upper = (mel_hz[m + 2] - freqs) / fdiff[m + 1]
        # C# stores the triangle as float32 first, then multiplies by the float32 enorm.
        # C# Math.Max(0, -0.0) yields +0, so canonicalise the -0 that numpy's maximum can return.
        triangle = (np.maximum(0.0, np.minimum(lower, upper)) + 0.0).astype(np.float32)
        enorm = np.float32(2.0 / (mel_hz[m + 2] - mel_hz[m]))
        weights[m] = (triangle * enorm).astype(np.float32)
    return weights


def emphasize(x):
    y = np.empty(len(x), dtype=np.float64)
    y[0] = x[0]
    y[1:] = x[1:] - float(PREEMPH) * x[:-1]
    return y


def fft(buf):
    n = len(buf)
    j = 0
    for i in range(1, n):
        bit = n >> 1
        while j & bit:
            j ^= bit
            bit >>= 1
        j ^= bit
        if i < j:
            buf[i], buf[j] = buf[j], buf[i]
    length = 2
    while length <= n:
        angle = -2 * np.pi / length
        wlen = complex(np.cos(angle), np.sin(angle))
        for start in range(0, n, length):
            w = 1 + 0j
            for i in range(length // 2):
                u, v = buf[start + i], buf[start + i + length // 2] * w
                buf[start + i], buf[start + i + length // 2] = u + v, u - v
                w *= wlen
        length <<= 1
    return buf[: n // 2 + 1]


def mel_frames(x, center_window, left_context=None):
    pad = NFFT // 2
    window = np.zeros(NFFT, dtype=np.float32)
    offset = (NFFT - WIN) // 2 if center_window else 0
    window[offset:offset + WIN] = hann(WIN)

    ctx = np.zeros(pad, dtype=np.float64) if left_context is None else np.asarray(left_context, dtype=np.float64)
    e = emphasize(np.concatenate([ctx, x]))

    fb = filterbank()
    frames = np.zeros((len(x) // HOP, NMELS), dtype=np.float32)
    for f in range(len(x) // HOP):
        seg = np.zeros(NFFT, dtype=np.float64)
        for i in range(NFFT):
            idx = f * HOP + i
            seg[i] = e[idx] if idx < len(e) else 0.0
        spec = fft((seg * window).astype(np.complex128))
        power = spec.real**2 + spec.imag**2
        for m in range(NMELS):
            sum_ = 0.0
            for k in range(NFFT // 2 + 1):
                sum_ += float(fb[m][k]) * float(power[k])
            frames[f][m] = np.float32(np.log(sum_ + LOG_GUARD))
    return frames


def checksum(values):
    return hashlib.sha256(np.asarray(values, dtype=np.float32).ravel().tobytes()).hexdigest()[:16]


def stats(values):
    v = np.asarray(values, dtype=np.float32).ravel()
    return round(float(v.mean()), 6), round(float(v.max()), 6), round(float(v.min()), 6)


def ramp(n, mult=7919):
    return (((np.arange(n) * mult) % 251) / 251.0 - 0.5).astype(np.float32)


if __name__ == "__main__":
    import librosa
    print("filterbank vs librosa max diff", float(np.abs(librosa.filters.mel(sr=SR, n_fft=NFFT, n_mels=NMELS, fmin=0.0, fmax=SR / 2.0, norm="slaney") - filterbank()).max()))

    x = ramp(6400)
    sortformer = mel_frames(x, center_window=False)
    nemotron = mel_frames(x, center_window=True)
    print("frames", sortformer.shape[0])
    print("sortformer", checksum(sortformer), stats(sortformer))
    print("nemotron", checksum(nemotron), stats(nemotron))

    a, b = ramp(3200), ramp(3200, 65537)
    first = mel_frames(a, center_window=True)
    second = mel_frames(b, center_window=True, left_context=a[-(NFFT // 2):])
    print("streamed", checksum(np.vstack([first, second])), stats(np.vstack([first, second])))

    print("filterbank checksum", checksum(filterbank()), stats(filterbank()))
