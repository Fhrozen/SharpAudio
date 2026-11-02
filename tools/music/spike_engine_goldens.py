"""Golden values for the committed engine test, measured at the smallest real duration so the test can
call the engine's own public path.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_engine_goldens.py

The 10 s case takes ~32 s in the container, which is too slow to commit. Seconds 1 gives t_lat 76, the
smallest a real duration can produce, so the committed test asserts the engine's actual public path in a
few seconds.

Noise: the engine calls the noise source once for the initial latent and once per step, so the source is
called steps + 1 times. The test supplies a deterministic source (ramp with offset = call index) because
numpy's PCG64 cannot be reproduced in C#; the same formula both languages evaluate identically.
"""

import hashlib
import pathlib
import sys
import time

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
SECONDS = 1
STEPS = 8
HEADROOM = int(5.0 * 44100 / 4096)
PROMPT = "a piano and strings over a slow beat"
ANCHOR, END, RATE = -6.2, 2.0, 0.0


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def t_from_logsnr(logsnr):
    return np.float32(round(1.0 / (1.0 + np.exp(logsnr)), 6))


def session(name):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    return ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                providers=["CPUExecutionProvider"])


def main():
    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()
    text_enc = session("text_encoder_q4")
    number = session("number_conditioner")
    dit = session("dit_q4")
    decoder = session("decoder_q4")

    latent = -(-(SECONDS + 6) * 44100 // 8192) * 2
    effective = -(-SECONDS * 44100 // 4096)
    valid = min(effective + HEADROOM, latent)
    count = 256 * latent

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    mask = [1] * len(ids) + [0] * (256 - len(ids))

    print(f"=== seconds {SECONDS}: t_lat {latent}, effective {effective}, valid {valid}, masked {latent - valid} ===")

    t0 = time.time()
    features = text_enc.run(None, {
        "input_ids": np.array([padded], np.int64),
        "attention_mask": np.array([mask], np.int64),
    })[0]
    print(f"text encoder  : {checksum(features)}  ({len(ids)} real tokens, pad ids {[0,0,0]} beyond prompt)")

    embedding = number.run(None, {"seconds": np.array([float(SECONDS)], np.float32)})[0]
    global_embed = embedding.reshape(1, 768)
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    print(f"global_embed  : {checksum(global_embed)}")
    print(f"cross_attn_cond: {checksum(cond)}")

    latent_mask = np.array([[i < valid for i in range(latent)]], dtype=np.bool_)
    print(f"padding mask  : {checksum(latent_mask.astype(np.uint8))}")

    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        t_out = t_from_logsnr(END - t_original * (END - ANCHOR))
        if t_original <= 0:
            t_out = np.float32(0.0)
        if t_original >= 1:
            t_out = np.float32(1.0)
        points.append(t_out)
    print(f"schedule      : {[float(v) for v in points]}")

    calls = 0
    x = ramp(count, calls).reshape(1, 256, latent)
    calls += 1
    local_add = np.zeros((1, 257, latent), np.float32)

    print("\n=== loop (noise source called once per step after the initial latent) ===")
    for step in range(STEPS):
        t_curr, t_next = points[step], points[step + 1]
        out = dit.run(None, {
            "x": x,
            "t": np.array([float(t_curr)], np.float32),
            "cross_attn_cond": cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": latent_mask,
        })[0]
        denoised = x - t_curr * out
        noise = ramp(count, calls).reshape(1, 256, latent)
        calls += 1
        x = (np.float32(1.0) - t_next) * denoised + t_next * noise
        print(f"  step {step} t={float(t_curr):.6f} dit {checksum(out)} x {checksum(x)}")

    audio = decoder.run(None, {"latents": x})[0]
    clamped = np.clip(audio, -1.0, 1.0)
    tail = np.repeat(latent_mask, 4096, axis=1)
    zeroed = clamped * tail
    interleaved = zeroed[0].T.reshape(-1)
    print(f"\n=== decoder, shape {audio.shape}, max abs {float(np.max(np.abs(audio))):.4f} ===")
    print(f"  raw        : {checksum(audio)}")
    print(f"  clamped    : {checksum(clamped)}")
    print(f"  + tail     : {checksum(zeroed)}")
    print(f"  interleaved: {checksum(interleaved)}")
    print(f"  first 4    : {[round(float(v), 6) for v in interleaved[:4]]}")
    print(f"  zeroed tail samples: {int(np.sum(tail[0] == 0))}")
    print(f"\nrun time (sessions already loaded): {time.time() - t0:.1f} s")

    # Clamp case: a constant noise source makes the decoder output exceed [-1, 1], so the clamp is
    # observable through the engine's public path rather than assumed.
    print("\n=== clamp case, constant 200.0 noise source ===")
    x = np.full((1, 256, latent), 200.0, np.float32)
    for step in range(STEPS):
        t_curr, t_next = points[step], points[step + 1]
        out = dit.run(None, {
            "x": x,
            "t": np.array([float(t_curr)], np.float32),
            "cross_attn_cond": cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": latent_mask,
        })[0]
        denoised = x - t_curr * out
        x = (np.float32(1.0) - t_next) * denoised + t_next * np.full((1, 256, latent), 200.0, np.float32)
    raw = decoder.run(None, {"latents": x})[0]
    clamped = np.clip(raw, -1.0, 1.0) * tail
    print(f"  raw max abs: {float(np.max(np.abs(raw))):.4f}")
    print(f"  clamped    : {checksum(clamped)}")
    print(f"  interleaved: {checksum(clamped[0].T.reshape(-1))}")
    print(f"  first 4    : {[round(float(v), 6) for v in clamped[0].T.reshape(-1)[:4]]}")


if __name__ == "__main__":
    main()
