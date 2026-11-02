"""Prints the DiT graph inputs with dims and dtypes, and how each conditioning input is consumed.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_graph_inputs.py

Step 17 recorded the names; this confirms the dims, because `local_add_cond` is applied by a Linear whose
in_features must match its last dim — that settles whether the engine passes the raw conditioning sequence
or something already broadcast to the latent length.
"""

import pathlib

import onnx

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"

DTYPES = {1: "float", 2: "uint8", 3: "int32", 6: "int64", 9: "string", 10: "float64", 12: "bool"}


def main():
    graph = onnx.load(str(BUNDLE / "onnx" / "dit_q4.onnx"), load_external_data=False).graph

    print("=== graph inputs ===")
    for value in list(graph.input) + list(graph.initializer):
        dims = [d.dim_param or d.dim_value for d in value.type.tensor_type.shape.dim] \
            if value.type.tensor_type.shape.dim else list(value.dims)
        print(f"  {value.name} {dims} {DTYPES.get(value.type.tensor_type.elem_type or value.data_type)}")

    print("=== graph outputs ===")
    for value in graph.output:
        dims = [d.dim_param or d.dim_value for d in value.type.tensor_type.shape.dim]
        print(f"  {value.name} {dims} {DTYPES.get(value.type.tensor_type.elem_type)}")

    # The Linear that consumes local_add_cond: its weight in_features is the dim the engine must supply.
    print("=== nodes consuming each conditioning input, with weight shapes ===")
    initializers = {init.name: init for init in graph.initializer}
    consumers = {}
    for node in graph.node:
        for arg in node.input:
            consumers.setdefault(arg, []).append(node)

    for name in ("local_add_cond", "cross_attn_cond", "global_embed"):
        for node in consumers.get(name, []):
            weights = [
                f"{a}[{list(initializers[a].dims)}]" if a in initializers else a
                for a in node.input
            ]
            print(f"  {name} -> {node.op_type} ({', '.join(weights)})")

    print("=== Pad node after the local embed ===")
    for node in graph.node:
        if node.op_type == "Pad":
            print("  ", node.name, [a for a in node.input])
            for arg in node.input:
                init = initializers.get(arg)
                if init is not None:
                    print("     ", arg, list(init.dims), list(init.int64_data or init.float_data))


if __name__ == "__main__":
    main()
