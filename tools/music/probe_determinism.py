"""Determinism check: run each graph twice with identical inputs in the same session.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_determinism.py

The DiT checksums reproduce across separate container runs, but the decoder's do not. That decides which
stage a committed golden test can assert bit-exactly.
"""

import hashlib
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16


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
    x = ramp(256 * T_LAT).reshape(1, 256, T_LAT)
    cond = ramp(257 * 768).reshape(1, 257, 768)
    embed = ramp(768).reshape(1, 768)
    mask = np.array([[i < 13 for i in range(T_LAT)]], dtype=np.bool_)

    dit = session("dit_q4")
    outs = [checksum(dit.run(None, {"x": x, "t": np.array([0.5], np.float32),
                                    "cross_attn_cond": cond, "global_embed": embed,
                                    "local_add_cond": np.zeros((1, 257, T_LAT), np.float32),
                                    "padding_mask": mask})[0]) for _ in range(3)]
    print(f"dit   : {outs}")

    dec = session("decoder_q4")
    outs = [checksum(dec.run(None, {"latents": x})[0]) for _ in range(3)]
    print(f"decoder: {outs}")

    te = session("text_encoder_q4")
    ids = np.array([[1, 2, 3] + [0] * 253], np.int64)
    am = np.array([[1, 1, 1] + [0] * 253], np.int64)
    outs = [checksum(te.run(None, {"input_ids": ids, "attention_mask": am})[0]) for _ in range(3)]
    print(f"text_enc: {outs}")

    nc = session("number_conditioner")
    outs = [checksum(nc.run(None, {"seconds": np.array([1.0], np.float32)})[0]) for _ in range(3)]
    print(f"number  : {outs}")


if __name__ == "__main__":
    main()
