"""Walk the DiT graph forward from `t` and `padding_mask`, printing each node with its constant
inputs resolved. Run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_graph_walk.py
"""

import pathlib

import onnx

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"


def main():
    graph = onnx.load(str(BUNDLE / "onnx" / "dit_q4.onnx"), load_external_data=False).graph
    initializers = {init.name: init for init in graph.initializer}
    consumers = {}
    for node in graph.node:
        for arg in node.input:
            consumers.setdefault(arg, []).append(node)

    def render(name):
        init = initializers.get(name)
        if init is None:
            return name
        values = list(init.float_data or init.int64_data)
        return f"{name}[{list(init.dims)}]={values[:6] if values else '<external>'}"

    def walk(name, limit=14):
        current = name
        for _ in range(limit):
            nodes = consumers.get(current, [])
            if not nodes:
                break
            node = nodes[0]
            print("  ", node.op_type, "(", ", ".join(render(a) for a in node.input), ")")
            nxt = next((out for out in node.output if out in consumers), None)
            if nxt is None:
                break
            current = nxt

    print("=== t ===")
    walk("t")
    print("=== padding_mask ===")
    walk("padding_mask")
    print("=== x ===")
    walk("x", limit=6)


if __name__ == "__main__":
    main()
