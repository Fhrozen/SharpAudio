"""Golden values for the committed music tests, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_golden_values.py

The earlier probes used numpy's PCG64, which C# cannot reproduce, so the committed tests could not
assert them. Every input here comes from an integer formula both languages evaluate identically, and
the session is pinned to one intra-op thread so parallel reduction order cannot change the bits —
otherwise the checksums are not reproducible from the C# engine.

Prints:
  1. the closed-form LogSNRShift schedule and the t values MusicScheduleGoldenTests asserts, printed
     to 6 decimals so the committed test can use them as literals — asserting against a double from
     exp() would depend on the platform's exp agreeing bit-for-bit with numpy's,
  2. DiT checksums at fixed t with all-valid, all-masked and single-position masks. Polarity itself
     cannot be read from the graph output — rotary position embeddings make rows position-dependent
     even with constant input — so it was settled by exposing the gate node, which C# cannot do. The
     committed test pins polarity by construction instead: the engine builds the mask as True = valid,
     so its output must match the all-valid golden, and a single-valid-position mask must match the
     single-position golden. An inverted engine would match the all-masked golden instead.
  4. the counter-golden for t read as a logsnr instead of the raw noise fraction, which is what proves
     the schedule's t is the value the graph wants.
  3. the pingpong step checksum, which pins the sampler arithmetic, plus the ramp checksums that pin
     the deterministic input itself — those need no ONNX, so the unconditional unit test can assert them.
  4. the node that consumes the cast mask, exposed as an extra output, so polarity is asserted
     directly instead of inferred: a gated position contributes zero, a kept position does not.

The gate node is exposed as an extra graph output in a second session, because ORT 1.20.1 has no
Python API for registering one. External data is resolved to absolute paths rather than read into the
model proto, otherwise the container runs out of memory. The gate node name is part of the exported
graph, so the committed test hardcodes it; if the bundle is re-exported the name changes and both the
name and the checksums must be recaptured.
"""

import hashlib
import pathlib

import numpy as np
import onnx
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
ANCHOR_LOGSNR = -6.2
LOGSNR_END = 2.0
STEPS = 8
T_LAT = 16
COND_DIM = 768
COND_SEQ = 257
IO_CHANNELS = 256


def ramp(count, seed_offset=0):
    """Deterministic float32 values from integer arithmetic only, so C# produces the same bits."""
    return np.array([((k * 7919 + 104729 + seed_offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def t_from_logsnr(logsnr):
    """SNR = (1 - t)^2 / t^2 for x_t = (1 - t) * x0 + t * x1, so logsnr = 2 * log((1 - t) / t).
    Rounded to 6 decimals and stored as float32, because the C# engine works in float32 and the
    checksums must be reproducible from it."""
    return np.float32(round(1.0 / (1.0 + np.exp(logsnr / 2.0)), 6))


def t_lat(seconds):
    return -(-(seconds + 6) * 44100 // 8192) * 2


def gate_session(gate_node):
    """A second session with the gate node exposed as an output; external data stays on disk."""
    model = onnx.load(str(BUNDLE / "onnx" / "dit_q4.onnx"), load_external_data=False)
    for init in model.graph.initializer:
        if init.data_location == onnx.TensorProto.EXTERNAL:
            for entry in init.external_data:
                if entry.key == "location":
                    entry.value = str(BUNDLE / "onnx" / entry.value)
                    break
    model.graph.output.append(
        onnx.helper.make_tensor_value_info(gate_node, onnx.TensorProto.FLOAT, None))
    options = ort.SessionOptions()
    options.intra_op_num_threads = 1
    return ort.InferenceSession(model.SerializeToString(), sess_options=options,
                                providers=["CPUExecutionProvider"])


def main():
    gate_node = "mul_354"
    options = ort.SessionOptions()
    options.intra_op_num_threads = 1
    session = ort.InferenceSession(str(BUNDLE / "onnx" / "dit_q4.onnx"), sess_options=options,
                                   providers=["CPUExecutionProvider"])

    print("=== schedule (steps = 8, anchor -6.2, end 2.0, rate 0) ===")
    for i in range(STEPS):
        logsnr = ANCHOR_LOGSNR + i / (STEPS - 1) * (LOGSNR_END - ANCHOR_LOGSNR)
        print(f"  {i}  logsnr {logsnr:.6f}  t {t_from_logsnr(logsnr):.6f}")
    print("\n=== t_lat ===")
    for seconds in (10, 30, 384):
        print(f"  {seconds} s -> t_lat {t_lat(seconds)}, decoder audio {t_lat(seconds) * 4096} samples")

    x = ramp(T_LAT * IO_CHANNELS).reshape(1, IO_CHANNELS, T_LAT)
    cond = ramp(COND_SEQ * COND_DIM).reshape(1, COND_SEQ, COND_DIM)
    global_embed = ramp(COND_DIM).reshape(1, COND_DIM)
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

    all_true = np.ones((1, T_LAT), np.bool_)
    all_false = np.zeros((1, T_LAT), np.bool_)
    only_first = np.zeros((1, T_LAT), np.bool_)
    only_first[0, 0] = True

    print("\n=== DiT checksums (deterministic inputs) ===")
    for i in range(STEPS):
        t_value = float(t_from_logsnr(ANCHOR_LOGSNR + i / (STEPS - 1) * (LOGSNR_END - ANCHOR_LOGSNR)))
        print(f"  step {i} t={t_value:.6f} all-valid: {checksum(run(t_value, all_true)[0])}")
    print(f"  t=0.5 all-valid      : {checksum(run(0.5, all_true)[0])}")
    print(f"  t=0.5 all-masked     : {checksum(run(0.5, all_false)[0])}")
    print(f"  t=0.5 only pos 0 valid: {checksum(run(0.5, only_first)[0])}")
    # If t were a logsnr, passing 0.5 would mean t_eff = sigmoid(0.5/2); that produces a different
    # output, so the two checksums together prove which reading the graph expects.
    t_as_logsnr = float(t_from_logsnr(0.5))
    print(f"  t=0.5 read as logsnr (t_eff={t_as_logsnr:.6f}): {checksum(run(t_as_logsnr, all_true)[0])}")

    print("\n=== pingpong step (pins the sampler arithmetic, all float32) ===")
    out = run(0.5, all_true)[0]
    t_next = t_from_logsnr(ANCHOR_LOGSNR + 1 / (STEPS - 1) * (LOGSNR_END - ANCHOR_LOGSNR))
    noise = ramp(T_LAT * IO_CHANNELS, seed_offset=1).reshape(1, IO_CHANNELS, T_LAT)
    denoised = x - np.float32(0.5) * out
    nxt = (np.float32(1.0) - t_next) * denoised + t_next * noise
    print(f"  t=0.5 -> t_next={t_next}: {checksum(nxt)}")
    print(f"  denoised only (t=0.5): {checksum(denoised)}")

    print("\n=== pure arithmetic, no ONNX (asserted by MusicSamplerGoldenTests) ===")
    print(f"  ramp(256*16)          : {checksum(x)}")
    print(f"  ramp(256*16, offset 1): {checksum(noise)}")
    print(f"  ramp(256*16, offset 2): {checksum(ramp(T_LAT * IO_CHANNELS, seed_offset=2))}")
    pure_dit = ramp(T_LAT * IO_CHANNELS, seed_offset=2).reshape(1, IO_CHANNELS, T_LAT)
    pure_denoised = x - np.float32(0.5) * pure_dit
    pure_step = (np.float32(1.0) - t_next) * pure_denoised + t_next * noise
    print(f"  step(t=0.5, t_next={t_next}, dit=ramp offset 2): {checksum(pure_step)}")
    print(f"  first 4 ramp values: {[float(v) for v in x[0, 0, :4]]}")

    print(f"\n=== gate node {gate_node}, per-position contribution (zero = excluded) ===")
    probe = gate_session(gate_node)
    for label, mask in (("all True ", all_true),
                        ("all False", all_false),
                        ("only pos 0 True", only_first),
                        ("only pos 0 False", ~only_first)):
        gated = probe.run(None, {
            "x": x,
            "t": np.array([0.5], np.float32),
            "cross_attn_cond": cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": mask,
        })[1]
        peak = np.max(np.linalg.norm(gated, axis=3), axis=0)[0]
        zero = [i for i, v in enumerate(peak) if v < 1e-9]
        print(f"  {label:16} shape {gated.shape}, zero latent positions "
              f"{[i - 64 for i in zero if i >= 64]}")


if __name__ == "__main__":
    main()
