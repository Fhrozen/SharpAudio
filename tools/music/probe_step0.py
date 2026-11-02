"""Resolve two mismatches between the committed engine test and the reference.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_step0.py

1. The reference checksums the padding mask through the same function it uses for tensors, i.e. after
   `astype(float32)`, so the committed test must encode the mask as float values rather than bytes.
2. The step: the reference evaluated `1.0 - t_next` in double, but C# is float32 throughout. Both are
   printed for every step so the committed test can use the float32 values, which is what the C# code
   actually produces.
"""

import hashlib
import sys
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT, VALID, STEPS = 16, 13, 8
ANCHOR, END = -6.2, 2.0


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def main():
    mask = np.array([1 if i < VALID else 0 for i in range(T_LAT)], np.uint8)
    print(f"mask as float32 : {checksum(mask)}")
    print(f"mask as bytes   : {hashlib.sha256(mask.tobytes()).hexdigest()[:16]}")

    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    dit = ort.InferenceSession(str(BUNDLE / "onnx" / "dit_q4.onnx"), sess_options=opts,
                               providers=["CPUExecutionProvider"])

    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()
    text_enc = ort.InferenceSession(str(BUNDLE / "onnx" / "text_encoder_q4.onnx"), sess_options=opts,
                                    providers=["CPUExecutionProvider"])
    number = ort.InferenceSession(str(BUNDLE / "onnx" / "number_conditioner.onnx"), sess_options=opts,
                                  providers=["CPUExecutionProvider"])

    PROMPT = "a piano and strings over a slow beat"
    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    real_mask = [1] * len(ids) + [0] * (256 - len(ids))

    features = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                   "attention_mask": np.array([real_mask], np.int64)})[0]
    embedding = number.run(None, {"seconds": np.array([10.0], np.float32)})[0]
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    glob = embedding.reshape(1, 768)
    print(f"text encoder {checksum(features)}  global_embed {checksum(glob)}  cond {checksum(cond)}")

    local = np.zeros((1, 257, T_LAT), np.float32)
    latent_mask = np.array([[i < VALID for i in range(T_LAT)]], dtype=np.bool_)

    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        raw = 1.0 / (1.0 + np.exp(END - t_original * (END - ANCHOR)))
        raw = 0.0 if t_original <= 0 else (1.0 if t_original >= 1 else raw)
        points.append(np.float32(raw))

    calls = 0
    x = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
    calls += 1
    print("\n=== step arithmetic, float32 (what C# does) ===")
    for step in range(STEPS):
        t_curr, t_next = points[step], points[step + 1]
        out = dit.run(None, {"x": x, "t": np.array([float(t_curr)], np.float32),
                             "cross_attn_cond": cond, "global_embed": glob,
                             "local_add_cond": local, "padding_mask": latent_mask})[0]
        noise = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
        calls += 1

        f32 = (np.float32(1.0) - t_next) * (x - t_curr * out) + t_next * noise
        dbl = ((1.0 - float(t_next)) * (x - t_curr * out) + float(t_next) * noise).astype(np.float32)
        print(f"  step {step} dit {checksum(out)} x_f32 {checksum(f32)} x_double {checksum(dbl)}")


if __name__ == "__main__":
    main()
