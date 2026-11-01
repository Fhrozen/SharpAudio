"""Step 19 gate: what does dit_q4's `t` input mean, and which way does `padding_mask` point?

Runs inside the spike image (see Dockerfile.spike), never on the host:
    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_sampler_gate.py

Answers three questions the C# sampler depends on, and prints the constants that
tests/SharpAudio.Api.Tests/MusicScheduleGoldenTests.cs asserts:
  1. the closed-form LogSNRShift schedule (rate 0 -> no length-dependent shift),
  2. whether `t` is the raw noise fraction in [0,1] or a logsnr value,
  3. whether padding_mask 1 means "valid" or "masked".

Both are answered structurally: a numeric probe with zero conditioning is degenerate (the model has
nothing to condition on, so the output is near-constant regardless of the mask). Tracing the nodes that
consume each input is decisive. If `t` goes straight into Sin/Cos it is the raw noise fraction (a
sinusoidal time embedding); if it goes through Sigmoid/Exp first, the graph expects a logsnr. For
`padding_mask`, the branch polarity of the first Where that consumes it decides what the mask selects.
"""

import math
import pathlib
import sys

import numpy as np
import onnx
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
ANCHOR_LOGSNR = -6.2
LOGSNR_END = 2.0
RATE = 0.0
STEPS = 8
T_LAT = 16
SEED = 1234

COND_DIM = 768
COND_SEQ = 257
IO_CHANNELS = 256


def logsnr_seq(steps):
    """rate 0 means no sequence-length shift, so the schedule is a straight line in logsnr."""
    if RATE == 0.0:
        return [ANCHOR_LOGSNR + i / (steps - 1) * (LOGSNR_END - ANCHOR_LOGSNR) for i in range(steps)]
    raise ValueError("the shipped config pins rate to 0")


def t_from_logsnr(logsnr):
    """SNR = (1 - t)^2 / t^2 for x_t = (1 - t) * x0 + t * x1, so logsnr = 2 * log((1 - t) / t)."""
    return 1.0 / (1.0 + math.exp(logsnr / 2.0))


def producers(graph):
    """value name -> node producing it; graph inputs have no producer."""
    out = {}
    for node in graph.node:
        for name in node.output:
            out[name] = node
    return out


def consumers(name, graph):
    return [node for node in graph.node if name in node.input]


def forward(name, consumers_by_input, limit=12):
    """Ops that consume `name`, following the single data path forward through the graph."""
    path = []
    current = name
    for _ in range(limit):
        nodes = consumers_by_input.get(current, [])
        if not nodes:
            break
        node = nodes[0]
        path.append(node.op_type)
        nxt = None
        for out_name in node.output:
            if out_name in consumers_by_input:
                nxt = out_name
                break
        if nxt is None:
            break
        current = nxt
    return " -> ".join(path)


def describe(node, initializers):
    """Node inputs with constant values resolved, so the multipliers on t and the mask branches are visible."""
    parts = []
    for arg in node.input:
        if arg in initializers:
            value = initializers[arg]
            flat = list(value.int64_data or value.float_data or [])
            shown = flat[:4]
            parts.append(f"{arg}={shown if shown else value.name}")
        else:
            parts.append(arg)
    return f"{node.op_type}({', '.join(parts)})"


def main():
    rng = np.random.default_rng(SEED)
    session = ort.InferenceSession(str(BUNDLE / "onnx" / "dit_q4.onnx"), providers=["CPUExecutionProvider"])

    print(f"onnxruntime {ort.__version__} · python {sys.version.split()[0]}")

    print("\n=== schedule (steps = 8, anchor -6.2, end 2.0, rate 0) ===")
    print("  i  logsnr      t = sigmoid(-logsnr/2)")
    for i in range(STEPS):
        logsnr = logsnr_seq(STEPS)[i]
        print(f"  {i}  {logsnr:8.6f}  {t_from_logsnr(logsnr):10.6f}")

    model = onnx.load(str(BUNDLE / "onnx" / "dit_q4.onnx"), load_external_data=False)
    graph = model.graph
    by_name = producers(graph)
    consumers_by_input = {}
    for node in graph.node:
        for arg in node.input:
            consumers_by_input.setdefault(arg, []).append(node)
    initializers = {init.name: init for init in graph.initializer}

    print("\n=== t: how the graph consumes it ===")
    for node in consumers("t", graph):
        print(f"  {describe(node, initializers)}")
    print(f"  forward path: t -> {forward('t', consumers_by_input)}")
    trig = [n.op_type for n in graph.node if n.op_type in ("Sin", "Cos") and "t" in n.input]
    pre = [n.op_type for n in graph.node if n.op_type in ("Sigmoid", "Exp", "Log") and "t" in n.input]
    print(f"  Sin/Cos on t directly: {trig or 'none'}")
    print(f"  Sigmoid/Exp/Log on t directly: {pre or 'none'}")
    print(f"  -> t is {'the raw noise fraction in [0,1]' if trig else 'a logsnr value'}")

    print("\n=== padding_mask: polarity of the first Where that consumes it ===")
    print(f"  forward path: padding_mask -> {forward('padding_mask', consumers_by_input)}")
    for node in consumers("padding_mask", graph):
        print(f"  {describe(node, initializers)}")
    wheres = [n for n in consumers("padding_mask", graph) if n.op_type == "Where"]
    if not wheres:
        print("  no Where consumes padding_mask directly; consumers:",
              sorted({n.op_type for n in consumers("padding_mask", graph)}))
    for node in wheres[:3]:
        # ONNX Where(condition, value_if_true, value_if_false)
        cond_index = node.input.index("padding_mask")
        print(f"  Where: padding_mask is input {cond_index} (the condition)")
        for i, arg in enumerate(node.input):
            if i == cond_index:
                continue
            producer = by_name.get(arg)
            print(f"    branch {i}: {arg} ({'zeros/initializer' if producer is None else producer.op_type})")
        print(f"    -> mask True selects the branch holding: {'zeros' if 'zeros' in str(node.input) else 'data'}")

    print("\n=== golden constants for MusicScheduleGoldenTests ===")
    print("  " + ", ".join(f"{t_from_logsnr(v):.6f}" for v in logsnr_seq(STEPS)))
    for seconds in (10, 30, 384):
        t_lat = math.ceil((seconds + 6) * 44100 / 8192) * 2
        print(f"  t_lat({seconds} s) = {t_lat}, decoder audio length = {t_lat * 4096} samples")


if __name__ == "__main__":
    sys.exit(main())
