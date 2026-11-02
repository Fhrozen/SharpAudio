"""Walk the DiT graph forward from each conditioning input, printing the first nodes that consume it.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_cond_paths.py

Step 17 recorded the IO names but not how `local_add_cond` is produced. Its dim is 257, which equals
`cross_attn_seq_len`, so it is a per-latent-position vector rather than the conditioning sequence — the
engine has to know which operation builds it before it can be computed from the text encoder output.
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

    def walk(name, limit=10):
        print(f"=== {name} ===")
        current = name
        for _ in range(limit):
            nodes = consumers.get(current, [])
            if not nodes:
                print("   (leaf: no node consumes it)")
                break
            node = nodes[0]
            print("  ", node.op_type, "(", ", ".join(render(a) for a in node.input), ")")
            nxt = next((out for out in node.output if out in consumers or out in graph.output), None)
            if nxt is None:
                break
            current = nxt

    for name in ("local_add_cond", "cross_attn_cond", "global_embed", "x", "padding_mask"):
        walk(name)

    # Every node that consumes local_add_cond, not just the first, in case it feeds more than one branch.
    print("=== all consumers of local_add_cond ===")
    for node in consumers.get("local_add_cond", []):
        print("  ", node.op_type, "(", ", ".join(render(a) for a in node.input), ") ->", node.output)

    print("=== initializers with dim 257 ===")
    for init in graph.initializer:
        if 257 in list(init.dims):
            print("  ", init.name, list(init.dims))


if __name__ == "__main__":
    main()
