"""Step arithmetic done in pure float32, matching C# operation by operation.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_step_exact.py

C# evaluates `denoised = x - t * dit` and `(1f - t_next) * denoised + t_next * noise` with every operand
as float32. numpy's float32 arrays do the same, so the reference must use np.float32 scalars throughout —
not Python doubles, which round differently. Compared against what the C# test produced for step 0
(b53cc91783e7936a).
"""

import hashlib
import pathlib
import sys

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT, VALID, STEPS = 16, 13, 8
ANCHOR, END = -6.2, 2.0
PROMPT = "a piano and strings over a slow beat"


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def main():
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    sess = lambda name: ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                             providers=["CPUExecutionProvider"])

    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()
    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    real_mask = [1] * len(ids) + [0] * (256 - len(ids))

    features = sess("text_encoder_q4").run(None, {"input_ids": np.array([padded], np.int64),
                                                  "attention_mask": np.array([real_mask], np.int64)})[0]
    embedding = sess("number_conditioner").run(None, {"seconds": np.array([10.0], np.float32)})[0]
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    glob = embedding.reshape(1, 768)
    local = np.zeros((1, 257, T_LAT), np.float32)
    latent_mask = np.array([[i < VALID for i in range(T_LAT)]], dtype=np.bool_)

    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        raw = 1.0 / (1.0 + np.exp(END - t_original * (END - ANCHOR)))
        raw = 0.0 if t_original <= 0 else (1.0 if t_original >= 1 else raw)
        points.append(np.float32(raw))

    calls = 0
    x = ramp(256 * T_LAT, calls)
    calls += 1

    print("=== pure float32 step ===")
    for step in range(STEPS):
        t_curr, t_next = points[step], points[step + 1]
        out = sess("dit_q4").run(None, {"x": x.reshape(1, 256, T_LAT),
                                        "t": np.array([float(t_curr)], np.float32),
                                        "cross_attn_cond": cond, "global_embed": glob,
                                        "local_add_cond": local, "padding_mask": latent_mask})[0]
        noise = ramp(256 * T_LAT, calls)
        calls += 1

        den = x - t_curr * out
        stepped = (np.float32(1.0) - t_next) * den + t_next * noise
        print(f"  step {step} t {float(t_curr)} dit {checksum(out)} x {checksum(stepped)}")
        x = stepped


if __name__ == "__main__":
    main()
