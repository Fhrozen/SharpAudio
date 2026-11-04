import numpy as np
import librosa

SR, NFFT, NMELS = 16000, 512, 128
FSP, MINLOGHZ = 200.0 / 3.0, 1000.0
MINLOGMEL, LOGSTEP = MINLOGHZ / FSP, np.log(6.4) / 27.0

def hz2mel(hz):
    return MINLOGMEL + np.log(max(hz, 1e-10) / MINLOGHZ) / LOGSTEP if hz >= MINLOGHZ else hz / FSP

def mel2hz(mel):
    return MINLOGHZ * np.exp(LOGSTEP * (mel - MINLOGMEL)) if mel >= MINLOGMEL else mel * FSP

nFreqs = NFFT // 2 + 1
fftFreqs = np.arange(nFreqs) * (SR / 2.0) / (nFreqs - 1)
melMin, melMax = hz2mel(0.0), hz2mel(SR / 2.0)
melPoints = melMin + (melMax - melMin) * np.arange(NMELS + 2) / (NMELS + 1)
melHz = np.array([mel2hz(m) for m in melPoints])
fdiff = np.diff(melHz)
W = np.zeros((NMELS, nFreqs), dtype=np.float32)
for m in range(NMELS):
    lower = (melHz[m] - fftFreqs) * -1.0 / fdiff[m]
    upper = (melHz[m + 2] - fftFreqs) / fdiff[m + 1]
    W[m] = np.maximum(0, np.minimum(lower, upper))
    enorm = 2.0 / (melHz[m + 2] - melHz[m])
    W[m] = (W[m] * enorm).astype(np.float32)

fb = librosa.filters.mel(sr=SR, n_fft=NFFT, n_mels=NMELS, fmin=0.0, fmax=SR / 2.0, norm="slaney")
print("nemotron-style vs librosa max diff", float(np.abs(fb - W).max()))
print("librosa row0", np.round(fb[0], 6)[:6])
print("mine row0", np.round(W[0], 6)[:6])
