"""What the decoder's RandomNormalLike node feeds, and whether it is live.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_decoder_random.py

If the node is live, the decoder is stochastic by construction: no seed, no thread pinning and no fixed
input can make its output reproducible. That decides what the committed engine test can assert.
"""

import pathlib

import numpy as np
import onnx

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"

model = onnx.load(str(BUNDLE / "onnx" / "decoder_q4.onnx"), load_external_data=False)
graph = model.graph

random_nodes = [n for n in graph.node if n.op_type == "RandomNormalLike"]
for node in random_nodes:
    print(f"{node.name}: inputs {list(node.input)} -> outputs {list(node.output)}")
    consumers = [n.name for n in graph.node if set(node.output) & set(n.input)]
    print(f"  consumers: {consumers}")
    for consumer in consumers:
        c = next(n for n in graph.node if n.name == consumer)
        print(f"    {c.op_type} {c.name} -> {list(c.output)}")

# Is the node's output reachable from a graph output?
reachable = set()
outputs = {o.name for o in graph.output}
by_output = {name: node for node in graph.node for name in node.output}
frontier = list(outputs)
while frontier:
    name = frontier.pop()
    if name in reachable:
        continue
    reachable.add(name)
    node = by_output.get(name)
    if node:
        frontier.extend(node.input)

for node in random_nodes:
    live = any(name in reachable for name in node.output)
    print(f"{node.name} reachable from graph output: {live}")

print("\ngraph inputs:", [(i.name, i.type.tensor_type.elem_type) for i in graph.input])
print("graph outputs:", [o.name for o in graph.output])
