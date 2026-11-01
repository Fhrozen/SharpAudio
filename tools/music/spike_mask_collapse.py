"""Golden checksum capture for the committed music tests, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_mask_collapse.py

Polarity cannot be settled from the graph output: rotary position embeddings make rows position-dependent
even with constant input, so a row-identity signature fails (all four cases returned "1 of 15 identical").
The decisive method is `spike_golden_values.py`, which exposes the gate node as an extra output. This script
is kept only to re-capture the checksums the committed test asserts.

Inputs come from an integer formula both languages evaluate identically, and the session is pinned to
one intra-op thread so reduction order cannot change the bits — otherwise the checksums are not
reproducible from the C# engine.
"""

import hashlib
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16
COND_DIM = 768
COND_SEQ = 257
IO_CHANNELS = 256


def ramp(count):
    """Deterministic float32 values from integer arithmetic only, so C# produces the same bits."""
    return np.array([((k * 7919 + 104729) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def main():
    options = ort.SessionOptions()
    options.intra_op_num_threads = 1
    session = ort.InferenceSession(str(BUNDLE / "onnx" / "dit_q4.onnx"), sess_options=options,
                                   providers=["CPUExecutionProvider"])

    row = ramp(IO_CHANNELS)
    x = np.tile(row, (T_LAT, 1)).astype(np.float32).reshape(1, IO_CHANNELS, T_LAT)
    cond = np.zeros((1, COND_SEQ, COND_DIM), np.float32)
    global_embed = np.zeros((1, COND_DIM), np.float32)
    local_add = np.zeros((1, COND_SEQ, T_LAT), np.float32)

    def run(mask):
        return session.run(None, {
            "x": x,
            "t": np.array([0.5], np.float32),
            "cross_attn_cond": cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": mask,
        })[0][0].T

    print("=== row-identity signature (inconclusive: rotary embeddings dominate) ===")
    only_first = np.zeros((1, T_LAT), np.bool_)
    only_first[0, 0] = True

    for label, mask in (("only pos 0 True ", only_first),
                        ("only pos 0 False", ~only_first)):
        row0 = run(mask)[0]
        baseline = run(np.ones((1, T_LAT), np.bool_))[0]
        inverted = run(np.zeros((1, T_LAT), np.bool_))[0]
        matches = "all-True" if np.allclose(row0, baseline, atol=1e-6) else \
                  "all-False" if np.allclose(row0, inverted, atol=1e-6) else "neither"
        print(f"  {label} row 0 matches {matches}")

    print("\n=== golden checksums for MusicEngineGoldenTests ===")
    all_true = np.ones((1, T_LAT), np.bool_)
    all_false = np.zeros((1, T_LAT), np.bool_)
    print(f"  t=0.5 all-True        : {checksum(run(all_true))}")
    print(f"  t=0.5 all-False       : {checksum(run(all_false))}")
    print(f"  t=0.5 only pos 0 True : {checksum(run(only_first))}")
    print(f"  t=0.5 only pos 0 False: {checksum(run(~only_first))}")


if __name__ == "__main__":
    main()
