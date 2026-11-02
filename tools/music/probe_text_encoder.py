"""How the text encoder consumes `attention_mask`, and whether learned padding is inside the graph.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_text_encoder.py

`padding_mode: "learned"` in config.json means padding positions are replaced with a learned embedding
rather than zeroed, so the engine cannot just pass pad ids and assume the mask handles it. This prints
every node that reads attention_mask, and runs a short prompt padded to 256 both ways so the difference
is measurable.
"""

import pathlib
import sys

import numpy as np
import onnx
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
MAX_LENGTH = 256
COND_DIM = 768
DTYPES = {1: "float", 2: "uint8", 3: "int32", 6: "int64", 9: "string", 10: "float64", 12: "bool"}


def checksum(arr):
    return hashlib_sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes())[:16]


def hashlib_sha256(data):
    import hashlib

    return hashlib.sha256(data).hexdigest()


def main():
    graph = onnx.load(str(BUNDLE / "onnx" / "text_encoder_q4.onnx"), load_external_data=False).graph

    print("=== inputs ===")
    for value in graph.input:
        dims = [d.dim_param or d.dim_value for d in value.type.tensor_type.shape.dim]
        print(f"  {value.name} {dims} {DTYPES.get(value.type.tensor_type.elem_type)}")

    print("=== initializers ===")
    for init in graph.initializer:
        print(f"  {init.name} {list(init.dims)} {DTYPES.get(init.data_type)}")

    print("=== nodes consuming attention_mask ===")
    for node in graph.node:
        if "attention_mask" in node.input:
            print("  ", node.op_type, "(", ", ".join(node.input), ") ->", node.output)

    # Follow each mask branch to the node that actually uses it, so it is clear whether the graph
    # implements attention masking or the mask only feeds an additive term.
    consumers = {}
    for node in graph.node:
        for arg in node.input:
            consumers.setdefault(arg, []).append(node)
    initializers = {init.name: init for init in graph.initializer}

    def render(name):
        init = initializers.get(name)
        if init is None:
            return name
        values = list(init.float_data or init.int64_data)
        return f"{name}[{list(init.dims)}]={values[:6] if values else '<external>'}"

    def walk(name, limit=12):
        print(f"=== mask path from {name} ===")
        current = name
        for _ in range(limit):
            nodes = consumers.get(current, [])
            if not nodes:
                print("   (leaf)")
                break
            node = nodes[0]
            print("  ", node.op_type, "(", ", ".join(render(a) for a in node.input), ")")
            nxt = next((out for out in node.output if out in consumers or out in graph.output), None)
            if nxt is None:
                break
            current = nxt

    for branch in ("_to_copy", "unsqueeze_52"):
        walk(branch)

    print("=== first nodes consuming input_ids ===")
    for node in graph.node:
        if "input_ids" in node.input:
            print("  ", node.op_type, "(", ", ".join(node.input), ") ->", node.output)

    # A short prompt padded to 256, run with the mask the engine would build and with an all-ones mask.
    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()
    session = ort.InferenceSession(str(BUNDLE / "onnx" / "text_encoder_q4.onnx"),
                                   sess_options=ort.SessionOptions(),
                                   providers=["CPUExecutionProvider"])

    prompt = "a piano and strings over a slow beat"
    ids = sp.bpe(sp.normalize(prompt, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    pad_id = state["pad_id"]
    padded = ids + [pad_id] * (MAX_LENGTH - len(ids))
    mask = [1] * len(ids) + [0] * (MAX_LENGTH - len(ids))

    def run(input_ids, attention_mask):
        return session.run(None, {
            "input_ids": np.array([input_ids], np.int64),
            "attention_mask": np.array([attention_mask], np.int64),
        })

    real = run(padded, mask)[0]
    all_ones = run(padded, [1] * MAX_LENGTH)[0]
    print(f"\nprompt tokens {len(ids)}, pad id {pad_id}")
    print(f"  padded + mask 0 for pad : {checksum(real)}")
    print(f"  padded + all-ones mask  : {checksum(all_ones)}")
    print(f"  padded row identical?     {np.allclose(real[0, len(ids):], 0)}")
    print(f"  first real token row     {[round(float(v), 6) for v in real[0, 0, :4]]}")
    print(f"  pad position row         {[round(float(v), 6) for v in real[0, len(ids), :4]]}")

    # Does the graph contain a learned padding embedding? Look for an initializer sized like one.
    print("\n=== initializers that could be a learned padding embedding ===")
    for init in graph.initializer:
        dims = list(init.dims)
        if dims and dims[-1] == COND_DIM and len(init.float_data) == COND_DIM:
            print("  ", init.name, dims, [round(float(v), 6) for v in list(init.float_data)[:4]])


if __name__ == "__main__":
    main()
