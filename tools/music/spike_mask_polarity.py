"""Numeric confirmation of the two open sampler semantics, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_mask_polarity.py

The graph walk (spike_graph_walk.py) already shows `t` feeding a sinusoidal time embedding, i.e. the
raw noise fraction in [0,1]. This script confirms it behaviourally and settles `padding_mask`
polarity, using nonzero conditioning — with all-zero conditioning the output is near-constant and the
mask cannot be distinguished at all, which is why the first attempt was inconclusive.

Prints the golden checksums that MusicEngineGoldenTests.cs asserts.
"""

import hashlib
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
SEED = 1234
T_LAT = 16
COND_DIM = 768
COND_SEQ = 257
IO_CHANNELS = 256


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def main():
    session = ort.InferenceSession(str(BUNDLE / "onnx" / "dit_q4.onnx"), providers=["CPUExecutionProvider"])
    rng = np.random.default_rng(SEED)

    x0 = rng.normal(0.0, 0.5, (1, IO_CHANNELS, T_LAT)).astype(np.float32)
    x1 = rng.normal(0.0, 1.0, (1, IO_CHANNELS, T_LAT)).astype(np.float32)
    cond = rng.normal(0.0, 0.02, (1, COND_SEQ, COND_DIM)).astype(np.float32)
    global_embed = rng.normal(0.0, 0.02, (1, COND_DIM)).astype(np.float32)
    local_add = np.zeros((1, COND_SEQ, T_LAT), np.float32)

    t_half = 0.5
    x_half = (1.0 - t_half) * x0 + t_half * x1

    def run(t_value, mask):
        return session.run(None, {
            "x": x_half,
            "t": np.array([t_value], np.float32),
            "cross_attn_cond": cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": mask,
        })[0]

    print("=== t as raw noise fraction (rectified-flow recovery x0 = x - t * out) ===")
    out = run(t_half, np.ones((1, T_LAT), np.bool_))
    recovered = x_half - t_half * out
    corr = float(np.corrcoef(recovered.ravel(), x0.ravel())[0, 1])
    print(f"  t = 0.5: r(recovered, x0) = {corr:.4f}")

    # If t were a logsnr, t = 0.5 would mean noise fraction sigmoid(-0.25) = 0.4378; the recovery
    # formula would use the wrong weight. Compare against the correct weight for that reading.
    t_eff = 1.0 / (1.0 + np.exp(-0.5 / 2.0))
    recovered_logsnr = x_half - t_eff * out
    print(f"  same output read as logsnr 0.5 (t_eff = {t_eff:.4f}): r = {float(np.corrcoef(recovered_logsnr.ravel(), x0.ravel())[0, 1]):.4f}")

    print("\n=== padding_mask polarity ===")
    x_partial = np.zeros((1, IO_CHANNELS, T_LAT), np.float32)
    x_partial[0, :, :12] = x0[0, :, :12]
    valid = np.zeros((1, T_LAT), np.bool_)
    valid[0, :12] = True

    for label, mask in (("mask=1 everywhere", np.ones((1, T_LAT), np.bool_)),
                        ("first 12 True", valid),
                        ("first 12 False", ~valid)):
        out_m = session.run(None, {
            "x": x_partial,
            "t": np.array([0.5], np.float32),
            "cross_attn_cond": cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": mask,
        })[0]
        rms_data = float(np.sqrt(np.mean(np.square(out_m[0, :, :12]))))
        rms_zero = float(np.sqrt(np.mean(np.square(out_m[0, :, 12:]))))
        print(f"  {label:16} RMS data region = {rms_data:.4f}, RMS zero region = {rms_zero:.4f}")

    print("\n=== golden checksums for MusicEngineGoldenTests ===")
    print(f"  t=0.5 all-valid mask : {checksum(out)}")
    print(f"  t=0.5 first-12-valid : {checksum(run(0.5, valid))}")
    print(f"  t=0.5 inverted       : {checksum(run(0.5, ~valid))}")
    print(f"  t=0.268941 (last step) all-valid: {checksum(run(0.268941, np.ones((1, T_LAT), np.bool_)))}")


if __name__ == "__main__":
    main()
