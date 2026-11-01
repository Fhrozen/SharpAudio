"""Read the attention branch inside dit_q4 directly, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_mask_probe.py

The graph output is polluted by the residual and the per-position MLP, so polarity cannot be read
there. Exposing the node that consumes the cast padding mask as an extra output makes the semantics
plain: a mask that excludes positions drives that branch to zero for the excluded rows, and a mask
that keeps positions leaves the branch active.

External data is resolved to absolute paths instead of being read into the model proto, otherwise the
container runs out of memory.

Prints the golden checksums MusicEngineGoldenTests.cs asserts.
"""

import hashlib
import pathlib

import numpy as np
import onnx
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
SEED = 1234
T_LAT = 16
COND_DIM = 768
COND_SEQ = 257
IO_CHANNELS = 256


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def mask_consumers(graph):
    """Nodes whose inputs include the cast mask, following the mask from the graph input forward."""
    name = "padding_mask"
    seen = []
    for _ in range(12):
        node = next((n for n in graph.node if name in n.input), None)
        if node is None:
            break
        seen.append(node)
        name = node.output[0]
    return seen


def main():
    model = onnx.load(str(BUNDLE / "onnx" / "dit_q4.onnx"), load_external_data=False)
    graph = model.graph

    for init in graph.initializer:
        if init.data_location == onnx.TensorProto.EXTERNAL:
            for entry in init.external_data:
                if entry.key == "location":
                    entry.value = str(BUNDLE / "onnx" / entry.value)
                    break

    chain = mask_consumers(graph)
    print("=== mask path ===")
    for node in chain:
        print(f"  {node.op_type:12} {', '.join(node.input)} -> {node.output[0]}")

    producer = {node.output[0]: node for node in graph.node}
    gate = next(n for n in chain if n.op_type == "Mul")
    other = next(a for a in gate.input if a in producer)
    walked = []
    name = other
    while name in producer and len(walked) < 8:
        walked.append((producer[name].op_type, name))
        name = producer[name].input[0]
    print(f"  gated operand {other}: {' <- '.join(o for o, _ in walked)}")

    graph.output.append(onnx.helper.make_tensor_value_info(gate.output[0], onnx.TensorProto.FLOAT, None))
    session = ort.InferenceSession(model.SerializeToString(), providers=["CPUExecutionProvider"])
    rng = np.random.default_rng(SEED)

    x = rng.normal(0.0, 0.5, (1, IO_CHANNELS, T_LAT)).astype(np.float32)
    cond = rng.normal(0.0, 0.02, (1, COND_SEQ, COND_DIM)).astype(np.float32)
    global_embed = rng.normal(0.0, 0.02, (1, COND_DIM)).astype(np.float32)
    local_add = np.zeros((1, COND_SEQ, T_LAT), np.float32)

    def run(t_value, mask):
        return session.run(None, {
            "x": x,
            "t": np.array([t_value], np.float32),
            "cross_attn_cond": cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": mask,
        })

    print("\n=== gate output per position, max over heads and head_dim ===")
    masks = [
        ("all True ", np.ones((1, T_LAT), np.bool_)),
        ("all False", np.zeros((1, T_LAT), np.bool_)),
        ("only latent 0 True", np.eye(T_LAT, dtype=np.bool_)[0:1]),
        ("only latent 0 False", (~np.eye(T_LAT, dtype=np.bool_))[0:1]),
    ]
    for label, mask in masks:
        gated = run(0.5, mask)[1]
        print(f"  {label:18} shape {gated.shape}")
        # axis 1 is heads, axis 3 is head_dim; axis 2 is the 64 memory + T_lat latent positions.
        peak = np.max(np.linalg.norm(gated, axis=3), axis=0)[0]
        zero = [i for i, v in enumerate(peak) if v < 1e-9]
        print(f"    zero positions: memory {[i for i in zero if i < 64]}, "
              f"latent {[i - 64 for i in zero if i >= 64]}")

    print("\n=== golden checksums for MusicEngineGoldenTests ===")
    all_true = np.ones((1, T_LAT), np.bool_)
    all_false = np.zeros((1, T_LAT), np.bool_)
    print(f"  t=0.5 all-True  : {checksum(run(0.5, all_true)[0])}")
    print(f"  t=0.5 all-False : {checksum(run(0.5, all_false)[0])}")
    print(f"  t=0.268941 all-True: {checksum(run(0.268941, all_true)[0])}")
    print(f"  t=0.956893 all-True: {checksum(run(0.956893, all_true)[0])}")


if __name__ == "__main__":
    main()
