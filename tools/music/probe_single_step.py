"""Single-step golden: the committed test can call the engine's loop with steps=1 and assert the result.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_single_step.py

With steps=1 the schedule is [1.0, 0.0], so t_next is 0 and the step is exactly `x - t * dit(x, t)`.
That is a different value from step 0 of the 8-step chain, so it needs its own golden. Both the raw
float32 cast and the 6-decimal rounded value are printed so the committed test can pick whichever the
C# engine reproduces.
"""

import hashlib
import pathlib
import sys

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16
VALID = 13
ANCHOR, END = -6.2, 2.0
PROMPT = "a piano and strings over a slow beat"
HEADROOM = int(5.0 * 44100 / 4096)


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def session(name):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    return ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                providers=["CPUExecutionProvider"])


def main():
    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()
    text_enc = session("text_encoder_q4")
    number = session("number_conditioner")
    dit = session("dit_q4")

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    mask = [1] * len(ids) + [0] * (256 - len(ids))

    features = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                   "attention_mask": np.array([mask], np.int64)})[0]
    embedding = number.run(None, {"seconds": np.array([10.0], np.float32)})[0]
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    latent_mask = np.array([[i < VALID for i in range(T_LAT)]], dtype=np.bool_)
    local_add = np.zeros((1, 257, T_LAT), np.float32)

    for steps in (1, 8):
        pts = []
        for i in range(steps + 1):
            t_original = 1.0 - i / steps
            raw = 1.0 / (1.0 + np.exp(END - t_original * (END - ANCHOR)))
            raw = 0.0 if t_original <= 0 else (1.0 if t_original >= 1 else raw)
            pts.append(np.float32(raw))

        calls = 0
        x = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
        calls += 1
        for step in range(steps):
            t_curr, t_next = pts[step], pts[step + 1]
            out = dit.run(None, {"x": x, "t": np.array([float(t_curr)], np.float32),
                                 "cross_attn_cond": cond, "global_embed": embedding.reshape(1, 768),
                                 "local_add_cond": local_add, "padding_mask": latent_mask})[0]
            noise = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
            calls += 1
            x = (np.float32(1.0) - t_next) * (x - t_curr * out) + t_next * noise
        print(f"steps {steps}: final x {checksum(x)}")

    # Interleave mapping on a deterministic decoder output, so the committed test can assert it without
    # the graph's randomness.
    audio = ramp(2 * 16 * 4096).reshape(1, 2, 16 * 4096)
    samples = np.zeros(2 * 16 * 4096, np.float32)
    for pos in range(T_LAT):
        if pos >= VALID:
            continue
        for ch in range(2):
            for off in range(4096):
                samples[(pos * 4096 + off) * 2 + ch] = np.clip(audio[0, ch, pos * 4096 + off], -1, 1)
    print(f"interleave: first 4 {[float(v) for v in samples[:4]]}, "
          f"pos 13 ch0 {[float(v) for v in samples[13 * 4096 * 2:13 * 4096 * 2 + 2]]}, "
          f"zeros {int(np.sum(samples == 0))}")


if __name__ == "__main__":
    main()
