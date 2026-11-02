"""Recapture the music goldens under the upstream schedule convention (sigmoid(-logsnr), steps+1 points,
forced endpoints) and the real padding mask.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_recapture.py

Step 19's committed values were captured with exp(logsnr/2) over 8 points, which does not agree with
upstream, so the schedule tests, the sampler step checksum and the DiT goldens all need new values.
Same conventions as spike_golden_values.py: integer-formula inputs (numpy's PCG64 is not reproducible in
C#) and one intra-op thread so reduction order cannot change the bits.
"""

import hashlib
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
IO_CHANNELS = 256
COND_SEQ = 257
COND_DIM = 768
T_LAT = 16
ANCHOR = -6.2
END = 2.0
STEPS = 8


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def t_from_logsnr(logsnr):
    return np.float32(round(1.0 / (1.0 + np.exp(logsnr)), 6))


def session(name):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    return ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                providers=["CPUExecutionProvider"])


X = ramp(IO_CHANNELS * T_LAT).reshape(1, IO_CHANNELS, T_LAT)
COND = ramp(COND_SEQ * COND_DIM).reshape(1, COND_SEQ, COND_DIM)
GLOBAL_EMBED = ramp(COND_DIM).reshape(1, COND_DIM)
LOCAL_ADD = np.zeros((1, COND_SEQ, T_LAT), np.float32)


def run_dit(dit, t, mask):
    out = dit.run(None, {
        "x": X,
        "t": np.array([float(t)], np.float32),
        "cross_attn_cond": COND,
        "global_embed": GLOBAL_EMBED,
        "local_add_cond": LOCAL_ADD,
        "padding_mask": np.array([mask], dtype=np.bool_),
    })[0]
    return checksum(out)


def main():
    dit = session("dit_q4")

    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        t_out = t_from_logsnr(END - t_original * (END - ANCHOR))
        if t_original <= 0:
            t_out = np.float32(0.0)
        if t_original >= 1:
            t_out = np.float32(1.0)
        points.append(t_out)

    print("=== schedule (steps+1 points, forced endpoints) ===")
    for i, t in enumerate(points):
        print(f"  point {i}: t={float(t):.6f}  dit {run_dit(dit, float(t), [True] * T_LAT)}")

    print("\n=== t read as logsnr instead of the noise fraction (counter-golden) ===")
    print(f"  raw t=0.5            : {run_dit(dit, 0.5, [True] * T_LAT)}")
    as_logsnr = round(1.0 / (1.0 + np.exp(0.5)), 6)
    print(f"  t = sigmoid(-0.5)    : {as_logsnr} -> {run_dit(dit, as_logsnr, [True] * T_LAT)}")

    print("\n=== padding mask, True = valid ===")
    for valid in (T_LAT, 13, 1, 0):
        mask = [i < valid for i in range(T_LAT)]
        print(f"  valid {valid:2}: mask {checksum(np.array(mask, np.uint8))} dit {run_dit(dit, 0.5, mask)}")

    print("\n=== pingpong step, t=0.5 t_next=0.925137 (unchanged arithmetic) ===")
    x = ramp(IO_CHANNELS * T_LAT)
    out = ramp(IO_CHANNELS * T_LAT, 2)
    noise = ramp(IO_CHANNELS * T_LAT, 1)
    stepped = x - 0.5 * out
    stepped = (1.0 - 0.925137) * stepped + 0.925137 * noise
    print(f"  step checksum: {checksum(stepped)}")

    print("\n=== pingpong step at a real schedule pair, t=0.994376 t_next=0.984480 ===")
    t, tn = 0.994376, 0.984480
    den = x - t * out
    print(f"  step checksum: {checksum((1.0 - tn) * den + tn * noise)}")

    print("\n=== ramp checksums (must be unchanged) ===")
    print(f"  offset 0: {checksum(ramp(IO_CHANNELS * T_LAT))}")
    print(f"  offset 1: {checksum(ramp(IO_CHANNELS * T_LAT, 1))}")
    print(f"  offset 2: {checksum(ramp(IO_CHANNELS * T_LAT, 2))}")


if __name__ == "__main__":
    main()
