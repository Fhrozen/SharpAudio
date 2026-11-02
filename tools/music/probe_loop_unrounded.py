"""Loop goldens with t as the raw float32 cast, not the 6-decimal rounded literal.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_loop_unrounded.py

The committed tests print 6-decimal values, and rounding changes the float32 for steps 1-6
(probe_schedule_rounding.py). If the engine casts the double straight to float32, the goldens must be
captured that way; the C# test then has to agree with numpy's exp at the bit level. This prints both so
the committed test can pick whichever the C# engine actually reproduces.
"""

import hashlib
import pathlib
import sys

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16
VALID = 13
ANCHOR, END, RATE, STEPS = -6.2, 2.0, 0.0, 8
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

    def points(rounded):
        out = []
        for i in range(STEPS + 1):
            t_original = 1.0 - i / STEPS
            raw = 1.0 / (1.0 + np.exp(END - t_original * (END - ANCHOR)))
            if t_original >= 1:
                raw = 1.0
            if t_original <= 0:
                raw = 0.0
            out.append(np.float32(round(raw, 6)) if rounded else np.float32(raw))
        return out

    for rounded in (False, True):
        pts = points(rounded)
        calls = 0
        x = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
        calls += 1
        print(f"\n=== t {'rounded' if rounded else 'raw'} ===")
        for step in range(STEPS):
            t_curr, t_next = pts[step], pts[step + 1]
            out = dit.run(None, {"x": x, "t": np.array([float(t_curr)], np.float32),
                                 "cross_attn_cond": cond, "global_embed": embedding.reshape(1, 768),
                                 "local_add_cond": local_add, "padding_mask": latent_mask})[0]
            denoised = x - t_curr * out
            noise = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
            calls += 1
            x = (np.float32(1.0) - t_next) * denoised + t_next * noise
            print(f"  step {step} t {float(t_curr):.17g} dit {checksum(out)} x {checksum(x)}")


if __name__ == "__main__":
    main()
