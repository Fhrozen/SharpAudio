"""What survives the decoder's randomness, checked by repeating runs in one process.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_decoder_survives.py

The random term is scaled by 0.01, so a raw sample whose magnitude is comfortably above 1.01 clamps to
exactly +/-1 no matter what the term draws. That makes clamped positions assertable even though the
decoder checksum is not. Masked positions are zeroed, so they are exactly 0 for the same reason.
"""

import hashlib
import pathlib
import sys

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
SECONDS = 1
STEPS = 8
HEADROOM = int(5.0 * 44100 / 4096)
PROMPT = "a piano and strings over a slow beat"
ANCHOR, END = -6.2, 2.0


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
    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()
    text_enc = session("text_encoder_q4")
    number = session("number_conditioner")
    dit = session("dit_q4")
    decoder = session("decoder_q4")

    latent = -(-(SECONDS + 6) * 44100 // 8192) * 2
    valid = min(-(-SECONDS * 44100 // 4096) + HEADROOM, latent)
    count = 256 * latent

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
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        t_out = t_from_logsnr(END - t_original * (END - ANCHOR))
        points.append(np.float32(0.0) if t_original <= 0 else (np.float32(1.0) if t_original >= 1 else t_out))

    def loop(noise_value=None):
        calls = 0
        if noise_value is None:
            x = ramp(count, calls).reshape(1, 256, latent)
        else:
            x = np.full((1, 256, latent), noise_value, np.float32)
        calls += 1
        local_add = np.zeros((1, 257, latent), np.float32)
        for step in range(STEPS):
            t_curr, t_next = points[step], points[step + 1]
            out = dit.run(None, {"x": x, "t": np.array([float(t_curr)], np.float32),
                                 "cross_attn_cond": cond, "global_embed": embedding.reshape(1, 768),
                                 "local_add_cond": local_add, "padding_mask": latent_mask})[0]
            denoised = x - t_curr * out
            noise = ramp(count, calls).reshape(1, 256, latent) if noise_value is None else \
                np.full((1, 256, latent), noise_value, np.float32)
            calls += 1
            x = (np.float32(1.0) - t_next) * denoised + t_next * noise
        return x

    tail = np.repeat(latent_mask, 4096, axis=1)

    def interleaved(x):
        audio = decoder.run(None, {"latents": x})[0]
        return audio, (np.clip(audio, -1.0, 1.0) * tail)[0].T.reshape(-1)

    print("ramp noise, three runs through the decoder:")
    x = loop()
    results = [checksum(interleaved(x)[1]) for _ in range(3)]
    print(f"  {results}")

    print("clamp case, three runs:")
    x2 = loop(noise_value=200.0)
    results = [checksum(interleaved(x2)[1]) for _ in range(3)]
    print(f"  {results}")

    # Positions that clamp reproducibly: raw magnitude well above the 0.01 random term.
    raw, inter = interleaved(x2)
    strong = np.where(np.abs(raw[0, 0, :4096]) > 1.05)[0]
    print(f"  samples with raw magnitude > 1.05 in channel 0: {len(strong)}")
    print(f"  first three such positions land on exactly 1.0: "
          f"{[bool(inter[p * 2] == 1.0) for p in strong[:3]]}")
    print(f"  second run, same positions: "
          f"{[bool(interleaved(x2)[1][p * 2] == 1.0) for p in strong[:3]]}")

    print(f"  masked positions are exactly 0 in both runs: "
          f"{bool(np.all(inter[valid * 4096 * 2:] == 0.0))}")
    print(f"  output length {inter.size}, all in [-1,1]: {bool(np.all(np.abs(inter) <= 1.0))}")


if __name__ == "__main__":
    main()
