import inspect
import nemo.collections.asr.parts.preprocessing.features as f

src = inspect.getsource(f)
for marker in ("self.fb", "mel_scale", "mel_norm", "def _get_stft_fbank_matrix"):
    i = src.find(marker)
    print("===", marker, i)
    if i >= 0:
        print(src[max(0, i - 900):i + 1200])
