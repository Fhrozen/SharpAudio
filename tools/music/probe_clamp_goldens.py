"""Clamp case through the engine's public path at one step, so the committed test can afford it.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_clamp_goldens.py

The clamp is only observable when the decoder output leaves [-1, 1], which a ramp-fed run does not
produce (max abs 0.5743). A constant noise source does. One step keeps it to a few seconds.
"""

import hashlib
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
SECONDS = 1
ANCHOR, END = -6.2, 2.0
HEADROOM = int(5.0 * 44100 / 4096)
PROMPT = "a piano and strings over a slow beat"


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
    sys_path = pathlib.Path(__file__).resolve().parent
    import sys
    sys.path.insert(0, str(sys_path))
    import spike_tokenizer as sp

    state = sp.load()
    text_enc = session("text_encoder_q4")
    number = session("number_conditioner")
    dit = session("dit_q4")
    decoder = session("decoder_q4")

    latent = -(-(SECONDS + 6) * 44100 // 8192) * 2
    valid = min(-(-SECONDS * 44100 // 4096) + HEADROOM, latent)

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    mask = [1] * len(ids) + [0] * (256 - len(ids))

    features = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                   "attention_mask": np.array([mask], np.int64)})[0]
    embedding = number.run(None, {"seconds": np.array([float(SECONDS)], np.float32)})[0]
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    latent_mask = np.array([[i < valid for i in range(latent)]], dtype=np.bool_)

    points = []
    for i in range(2):
        t_original = 1.0 - i
        t_out = t_from_logsnr(END - t_original * (END - ANCHOR))
        points.append(np.float32(0.0) if t_original >= 1 else np.float32(1.0))
    print(f"schedule (steps 1): {[float(v) for v in points]}")

    x = np.full((1, 256, latent), 200.0, np.float32)
    out = dit.run(None, {"x": x, "t": np.array([1.0], np.float32),
                         "cross_attn_cond": cond, "global_embed": embedding.reshape(1, 768),
                         "local_add_cond": np.zeros((1, 257, latent), np.float32),
                         "padding_mask": latent_mask})[0]
    print(f"step 0 dit {checksum(out)}")
    x = (np.float32(1.0) - 0.0) * (x - 1.0 * out) + 0.0 * np.full((1, 256, latent), 200.0, np.float32)
    print(f"step 0 x     {checksum(x)}")

    audio = decoder.run(None, {"latents": x})[0]
    clamped = np.clip(audio, -1.0, 1.0)
    tail = np.repeat(latent_mask, 4096, axis=1)
    zeroed = clamped * tail
    interleaved = zeroed[0].T.reshape(-1)
    print(f"decoder raw  : {checksum(audio)}  max abs {float(np.max(np.abs(audio))):.4f}")
    print(f"clamped      : {checksum(clamped)}")
    print(f"+ tail       : {checksum(zeroed)}")
    print(f"interleaved  : {checksum(interleaved)}")
    print(f"first 4      : {[round(float(v), 6) for v in interleaved[:4]]}")
    print(f"clamped count: {int(np.sum(np.abs(audio) > 1.0))} of {audio.size} samples exceed [-1, 1]")
    print(f"min {float(np.min(audio)):.6f} max {float(np.max(audio)):.6f}")
    print(f"tail samples zeroed: {int(np.sum(tail[0] == 0))}")


if __name__ == "__main__":
    main()
