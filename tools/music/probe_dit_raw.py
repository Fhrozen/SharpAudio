"""DiT goldens at the schedule points using the raw float32 cast, not a 6-decimal literal.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_dit_raw.py

The committed C# test passes `(float)MusicSchedule.BuildSchedule(8)[i]`, and a probe confirmed C#
Math.Exp produces the same float32 as numpy for these nine points. Rounding to 6 decimals changes the
float32 for points 1-6, so the goldens must be captured from the raw values. Inputs follow the
committed-test conventions (ramp, all-valid mask) so the checksums are directly comparable.
"""

import hashlib
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT, COND_SEQ, COND_DIM, STEPS = 16, 257, 768, 8
ANCHOR, END = -6.2, 2.0


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def main():
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    dit = ort.InferenceSession(str(BUNDLE / "onnx" / "dit_q4.onnx"), sess_options=opts,
                               providers=["CPUExecutionProvider"])

    x = ramp(256 * T_LAT).reshape(1, 256, T_LAT)
    cond = ramp(COND_SEQ * COND_DIM).reshape(1, COND_SEQ, COND_DIM)
    glob = ramp(COND_DIM).reshape(1, COND_DIM)
    local = np.zeros((1, COND_SEQ, T_LAT), np.float32)
    all_valid = np.array([[True] * T_LAT], dtype=np.bool_)

    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        raw = 1.0 / (1.0 + np.exp(END - t_original * (END - ANCHOR)))
        raw = 0.0 if t_original <= 0 else (1.0 if t_original >= 1 else raw)
        points.append(np.float32(raw))

    print("=== DiT at raw float32 schedule points, all-valid mask ===")
    for i, t in enumerate(points):
        out = dit.run(None, {"x": x, "t": np.array([float(t)], np.float32),
                             "cross_attn_cond": cond, "global_embed": glob,
                             "local_add_cond": local, "padding_mask": all_valid})[0]
        print(f"  point {i} t {float(t):.17g} -> {checksum(out)}")

    print(f"\nt 0.5 counter-golden: {checksum(dit.run(None, {'x': x, 't': np.array([0.5], np.float32), 'cross_attn_cond': cond, 'global_embed': glob, 'local_add_cond': local, 'padding_mask': all_valid})[0])}")
    valid13 = np.array([[i < 13 for i in range(T_LAT)]], dtype=np.bool_)
    print(f"valid 13 at t 0.5: {checksum(dit.run(None, {'x': x, 't': np.array([0.5], np.float32), 'cross_attn_cond': cond, 'global_embed': glob, 'local_add_cond': local, 'padding_mask': valid13})[0])}")


if __name__ == "__main__":
    main()
