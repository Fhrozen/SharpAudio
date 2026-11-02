"""Why the decoder graph is not bit-reproducible while the DiT is.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_decoder_nondeterminism.py

Node type counts for the decoder, plus a check of whether the difference is a whole-tensor reduction
order or a single op. If the decoder cannot be asserted bit-exactly, the committed engine test must assert
properties that survive it: clamped positions land on exactly +/-1, masked positions on exactly 0.
"""

import collections
import hashlib
import pathlib

import numpy as np
import onnx
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def main():
    model = onnx.load(str(BUNDLE / "onnx" / "decoder_q4.onnx"), load_external_data=False)
    counts = collections.Counter(node.op_type for node in model.graph.node)
    print("decoder node types:", dict(sorted(counts.items())))

    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    session = ort.InferenceSession(str(BUNDLE / "onnx" / "decoder_q4.onnx"), sess_options=opts,
                                   providers=["CPUExecutionProvider"])

    x = ramp(256 * T_LAT).reshape(1, 256, T_LAT)
    outs = [checksum(session.run(None, {"latents": x})[0]) for _ in range(4)]
    print("decoder runs:", outs)

    # Which latent position first differs? If the difference is confined to a few positions, it is a
    # reduction-order effect rather than a whole-tensor one.
    first = session.run(None, {"latents": x})[0]
    second = session.run(None, {"latents": x})[0]
    diff = np.abs(first - second)
    print(f"max abs diff: {float(np.max(diff)):.6f}, differing samples: {int(np.sum(diff > 0))} of {first.size}")
    print(f"first differing sample index: {int(np.argmax(diff > 0))}")

    # A small input that is exactly zero: if the output still varies, the graph carries state.
    zero = np.zeros((1, 256, T_LAT), np.float32)
    outs = [checksum(session.run(None, {"latents": zero})[0]) for _ in range(3)]
    print("decoder zero input:", outs)

    # DiT for comparison.
    dit_opts = ort.SessionOptions()
    dit_opts.intra_op_num_threads = 1
    dit = ort.InferenceSession(str(BUNDLE / "onnx" / "dit_q4.onnx"), sess_options=dit_opts,
                               providers=["CPUExecutionProvider"])
    counts = collections.Counter(node.op_type for node in onnx.load(
        str(BUNDLE / "onnx" / "dit_q4.onnx"), load_external_data=False).graph.node)
    print("dit node types:", dict(sorted(counts.items())))
    outs = [checksum(dit.run(None, {"x": x, "t": np.array([0.5], np.float32),
                                    "cross_attn_cond": ramp(257 * 768).reshape(1, 257, 768),
                                    "global_embed": ramp(768).reshape(1, 768),
                                    "local_add_cond": np.zeros((1, 257, T_LAT), np.float32),
                                    "padding_mask": np.array([[i < 13 for i in range(T_LAT)]], dtype=np.bool_)})[0])
            for _ in range(3)]
    print("dit runs:", outs)


if __name__ == "__main__":
    main()
