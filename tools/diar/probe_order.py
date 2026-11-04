# Compare NeMo post-processing order (min_on before gap merge) vs VadSegmenter order (merge then min_on).
import numpy as np
import onnxruntime as ort
import soundfile as sf
import torch
from nemo.collections.asr.models import SortformerEncLabelModel
from nemo.collections.asr.parts.utils.vad_utils import load_postprocessing_from_yaml, ts_vad_post_processing

NEMO = "/cache/diar-checkpoint/sortformer_v2.nemo"
WAV = "/spike/out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav"
OUT = "/cache/diar-checkpoint/sortformer_v2.onnx"
YAML = "/spike/tools/diar/plan_postproc.yaml"

ONSET, OFFSET, PAD_ON, PAD_OFF, MIN_ON, MIN_OFF = 0.641, 0.561, 0.229, 0.079, 0.511, 0.296
FRAME = 0.080

model = SortformerEncLabelModel.restore_from(NEMO, map_location="cpu")
model.streaming_mode = False
model.eval()
audio, sr = sf.read(WAV)
x = np.asarray(audio, dtype=np.float32)
xp = x * (1.0 / (x.max() + 1e-3))
t = torch.from_numpy(xp).unsqueeze(0)
length = torch.tensor([len(x)], dtype=torch.long)
features, flen = model.preprocessor(input_signal=t, length=length)
features = features[:, :, : int(flen.max())]
probs = ort.InferenceSession(OUT).run(None, {"features": features.numpy(), "features_length": flen.numpy()})[0]
params = load_postprocessing_from_yaml(YAML)


def hysteresis(p, spk):
    segs, cur, start = [], False, 0
    for i, v in enumerate(p[:, spk]):
        if not cur and v > ONSET:
            cur, start = True, i
        elif cur and v < OFFSET:
            cur = False
            segs.append((start * FRAME, i * FRAME))
    if cur:
        segs.append((start * FRAME, len(p) * FRAME))
    return [(max(0.0, s - PAD_ON), e + PAD_OFF) for s, e in segs if e + PAD_OFF > max(0.0, s - PAD_ON)]


def merge(segs):
    out = []
    for s, e in sorted(segs):
        if out and out[-1][1] >= s:
            out[-1] = (out[-1][0], max(out[-1][1], e))
        else:
            out.append((s, e))
    return out


def short(segs, m):
    return [(s, e) for s, e in segs if e - s >= m]


def gaps(segs):
    return [(segs[i - 1][1], segs[i][0]) for i in range(1, len(segs))]


def nemo_order(p, spk):
    segs = merge(hysteresis(p, spk))
    segs = short(segs, MIN_ON)
    return merge(segs + [g for g in gaps(segs) if g[1] - g[0] < MIN_OFF])


def vad_order(p, spk):
    segs = merge(hysteresis(p, spk))
    short_gaps = [g for g in gaps(segs) if g[1] - g[0] < MIN_OFF]
    return short(merge(segs + short_gaps), MIN_ON)


diffs = 0
for spk in range(4):
    a = [[round(s, 3), round(e, 3)] for s, e in nemo_order(probs[0], spk)]
    b = [[round(s, 3), round(e, 3)] for s, e in vad_order(probs[0], spk)]
    if a != b:
        diffs += 1
        print(f"spk{spk} nemo {a}")
        print(f"spk{spk} vad  {b}")
print("order differs for", diffs, "speakers on the fixture")
