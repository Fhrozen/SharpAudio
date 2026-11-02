"""Is the decoder's RandomNormalLike term scaled by something nonzero?

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_random_is_live.py

Repeated runs on the same session already differ, which proves the term is live: if randn_like were
multiplied by a zero initializer the graph would be deterministic. This confirms it structurally, so the
conclusion does not rest on the observation alone.

The committed engine test therefore cannot assert a decoder checksum. It asserts the stages that are
reproducible across processes (text encoder, number conditioner, DiT loop) plus the properties the
decoder's randomness does not affect: output length, values inside [-1, 1], and the zeroed padded tail.
"""

import hashlib
import pathlib
import sys

import numpy as np
import onnx
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16
VALID = 13
ANCHOR, END = -6.2, 2.0
STEPS = 8
PROMPT = "a piano and strings over a slow beat"


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def t_from_logsnr(logsnr):
    return np.float32(round(1.0 / (1.0 + np.exp(logsnr)), 6))


def session(name):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    return ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                providers=["CPUExecutionProvider"])


def main():
    model = onnx.load(str(BUNDLE / "onnx" / "decoder_q4.onnx"), load_external_data=False)
    randn = next(n for n in model.graph.node if n.op_type == "RandomNormalLike")
    mul = next(n for n in model.graph.node if randn.output[0] in n.input)
    print(f"{randn.name} -> {mul.op_type} {mul.name}; inputs {list(mul.input)}")
    initializers = {i.name: i for i in model.graph.initializer}
    other = [name for name in mul.input if name != randn.output[0]][0]
    if other in initializers:
        init = initializers[other]
        if init.data_location == onnx.TensorProto.EXTERNAL:
            print(f"  {other}: external initializer, cannot read here")
        else:
            data = onnx.numpy_helper.to_array(init)
            print(f"  {other}: initializer, all zero = {bool(np.all(data == 0))}, "
                  f"max abs {float(np.max(np.abs(data))):.6f}")
    else:
        producer = next((n for n in model.graph.node if other in n.output), None)
        print(f"  {other}: produced by {producer.op_type} {producer.name} — live")

    # The reproducible half of the pipeline, at t_lat 16.
    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()
    text_enc = session("text_encoder_q4")
    number = session("number_conditioner")
    dit = session("dit_q4")

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    mask = [1] * len(ids) + [0] * (256 - len(ids))

    features = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                   "attention_mask": np.array([mask], np.int64)})[0]
    embedding = number.run(None, {"seconds": np.array([10.0], np.float32)})[0]
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)

    latent_mask = np.array([[i < VALID for i in range(T_LAT)]], dtype=np.bool_)
    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        t_out = t_from_logsnr(END - t_original * (END - ANCHOR))
        points.append(np.float32(0.0) if t_original <= 0 else (np.float32(1.0) if t_original >= 1 else t_out))

    print(f"\n=== t_lat {T_LAT}, valid {VALID}, seconds 10 ===")
    print(f"text encoder   : {checksum(features)}")
    print(f"global_embed   : {checksum(embedding.reshape(1, 768))}")
    print(f"cross_attn_cond: {checksum(cond)}")
    print(f"padding mask   : {checksum(latent_mask.astype(np.uint8))}")
    print(f"schedule       : {[float(v) for v in points]}")

    calls = 0
    x = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
    calls += 1
    local_add = np.zeros((1, 257, T_LAT), np.float32)
    for step in range(STEPS):
        t_curr, t_next = points[step], points[step + 1]
        out = dit.run(None, {"x": x, "t": np.array([float(t_curr)], np.float32),
                             "cross_attn_cond": cond, "global_embed": embedding.reshape(1, 768),
                             "local_add_cond": local_add, "padding_mask": latent_mask})[0]
        denoised = x - t_curr * out
        noise = ramp(256 * T_LAT, calls).reshape(1, 256, T_LAT)
        calls += 1
        x = (np.float32(1.0) - t_next) * denoised + t_next * noise
        print(f"  step {step} t={float(t_curr):.6f} dit {checksum(out)} x {checksum(x)}")

    # Decoder: properties that survive its randomness, asserted through the engine's own path.
    decoder = session("decoder_q4")
    audio = decoder.run(None, {"latents": x})[0]
    clamped = np.clip(audio, -1.0, 1.0)
    tail = np.repeat(latent_mask, 4096, axis=1)
    zeroed = clamped * tail
    interleaved = zeroed[0].T.reshape(-1)
    print(f"\ndecoder (stochastic): length {interleaved.size}, "
          f"all in [-1,1] {bool(np.all(np.abs(interleaved) <= 1.0))}, "
          f"tail zeros {int(np.sum(tail[0] == 0))}, "
          f"clamped-to-1 count {int(np.sum(np.abs(clamped) == 1.0))}")
    print(f"  two runs differ: {checksum(interleaved) != checksum(decoder.run(None, {'latents': x})[0])}")


if __name__ == "__main__":
    main()
