"""Does the decoder clamp, and what does the last sampler step do?

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_decoder_clip.py

The README says the decoder output is clamped to [-1, 1]. If the clamp is inside the graph, the engine
does not need one; if it is not, the engine must clamp before writing WAV. Feeding an input large enough
to exceed the range settles it.
"""

import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"


def main():
    graph_ort = ort.InferenceSession(str(BUNDLE / "onnx" / "decoder_q4.onnx"),
                                     sess_options=ort.SessionOptions(),
                                     providers=["CPUExecutionProvider"])

    print("=== decoder node types ===")
    counts = {}
    for node in graph_ort.get_inputs() and []:
        pass

    import onnx

    graph = onnx.load(str(BUNDLE / "onnx" / "decoder_q4.onnx"), load_external_data=False).graph
    for node in graph.node:
        counts[node.op_type] = counts.get(node.op_type, 0) + 1
    print("  ", sorted(counts.items(), key=lambda kv: -kv[1])[:12])
    print("  Clip nodes:", [n.name for n in graph.node if n.op_type == "Clip"])

    # An input that would produce values outside [-1, 1] if nothing clamped.
    big = np.full((1, 256, 16), 200.0, np.float32)
    audio = graph_ort.run(None, {"latents": big})[0]
    print(f"\n  large input -> shape {audio.shape}, min {float(np.min(audio)):.4f}, "
          f"max {float(np.max(audio)):.4f}")
    print(f"  saturated at exactly 1.0: {bool(np.any(np.abs(audio) == 1.0))}")

    print("\n=== number_conditioner input dtype ===")
    nc = ort.InferenceSession(str(BUNDLE / "onnx" / "number_conditioner.onnx"),
                              sess_options=ort.SessionOptions(), providers=["CPUExecutionProvider"])
    for value in nc.get_inputs():
        print(f"  {value.name} {value.shape} {value.type}")
    for value in nc.get_outputs():
        print(f"  out {value.name} {value.shape} {value.type}")

    print("=== dit / text encoder input dtypes ===")
    for name in ("dit_q4", "text_encoder_q4"):
        sess = ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"),
                                    sess_options=ort.SessionOptions(), providers=["CPUExecutionProvider"])
        for value in sess.get_inputs():
            print(f"  {name}.{value.name} {value.shape} {value.type}")
        for value in sess.get_outputs():
            print(f"  {name}.out {value.name} {value.shape} {value.type}")


if __name__ == "__main__":
    main()
