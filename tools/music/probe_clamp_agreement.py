"""Does the clamp agree across runs at a given margin? Count disagreements, not just a boolean.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_clamp_agreement.py

The decoder's random term is scaled by 0.01 but enters early, so the run-to-run difference is large
(mean ~0.9 per sample). That makes a per-position clamp assertion unreliable, so the committed test
asserts only what construction guarantees: length, range, exactly-zero tail, and that clamping actually
happened. This script measures how many positions disagree, to confirm that choice.
"""

import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16
VALID = 13
STEPS = 8
ANCHOR, END = -6.2, 2.0
PROMPT = "a piano and strings over a slow beat"


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def t_from_logsnr(logsnr):
    return np.float32(round(1.0 / (1.0 + np.exp(logsnr)), 6))


def session(name):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    return ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                providers=["CPUExecutionProvider"])


def main():
    sys_path = pathlib.Path(__file__).resolve().parent
    import sys
    sys.path.insert(0, str(sys_path))
    import spike_tokenizer as sp

    state = sp.load()
    text_enc = session("text_encoder_q4")
    number = session("number_conditioner")
    dit = session("dit_q4")
    decoder = session("decoder_q4")

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    mask = [1] * len(ids) + [0] * (256 - len(ids))

    features = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                   "attention_mask": np.array([mask], np.int64)})[0]
    embedding = number.run(None, {"seconds": np.array([10.0], np.float32)})[0]
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    latent_mask = np.array([[i < VALID for i in range(T_LAT)]], dtype=np.bool_)

    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        t_out = t_from_logsnr(END - t_original * (END - ANCHOR))
        points.append(np.float32(0.0) if t_original <= 0 else (np.float32(1.0) if t_original >= 1 else t_out))

    x = np.full((1, 256, T_LAT), 200.0, np.float32)
    local_add = np.zeros((1, 257, T_LAT), np.float32)
    for step in range(STEPS):
        t_curr, t_next = points[step], points[step + 1]
        out = dit.run(None, {"x": x, "t": np.array([float(t_curr)], np.float32),
                             "cross_attn_cond": cond, "global_embed": embedding.reshape(1, 768),
                             "local_add_cond": local_add, "padding_mask": latent_mask})[0]
        denoised = x - t_curr * out
        x = (np.float32(1.0) - t_next) * denoised + t_next * np.full((1, 256, T_LAT), 200.0, np.float32)

    runs = [decoder.run(None, {"latents": x})[0] for _ in range(4)]
    tail = np.repeat(latent_mask, 4096, axis=1)

    for margin in (1.1, 1.5, 2.0, 3.0, 5.0, 10.0):
        strong = np.where(np.abs(runs[0]) > margin)[0]
        disagree = sum(int(np.sum(np.clip(runs[k], -1, 1).flat[strong] != np.clip(runs[0], -1, 1).flat[strong]))
                       for k in range(1, 4))
        print(f"margin {margin}: {len(strong)} samples, disagreements across 3 pairs: {disagree}")

    # Where is the difference concentrated? Per latent position, in the valid region.
    per_position = [float(np.max(np.abs(runs[0][0, 0, p * 4096:(p + 1) * 4096] -
                                        runs[1][0, 0, p * 4096:(p + 1) * 4096]))) for p in range(VALID)]
    print(f"per-position max diff (valid region): {[round(v, 4) for v in per_position]}")

    masked = np.where(tail[0] == 0)[0]
    print(f"\nconstruction-guaranteed properties, all four runs:")
    print(f"  length {runs[0].size}")
    print(f"  all in [-1,1] after clamp: {all(bool(np.all(np.abs(np.clip(r, -1, 1)) <= 1.0)) for r in runs)}")
    print(f"  tail ({len(masked)} samples) exactly 0: "
          f"{all(bool(np.all((np.clip(r, -1, 1) * tail)[0, 0, masked] == 0.0)) for r in runs)}")
    print(f"  contains exactly 1.0: {all(bool(np.any(np.clip(r, -1, 1) == 1.0)) for r in runs)}")
    print(f"  contains exactly -1.0: {all(bool(np.any(np.clip(r, -1, 1) == -1.0)) for r in runs)}")
    print(f"  ramp case clamps nothing: {not bool(np.any(np.abs(runs[0]) > 1.0))}")


if __name__ == "__main__":
    main()
