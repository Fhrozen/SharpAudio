"""Extra values the committed engine test needs, at seconds 1 (t_lat 76), 8 steps, ramp noise.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_engine_asserts.py

The engine's public path returns interleaved stereo float, so the test can only assert what is visible in
that array: the checksum, the first samples, the zeroed tail, and one position where the clamp actually
fired. Counter-goldens (all-ones attention mask, no clamp, no tail zeroing) are recorded here as the
proof that the engine's choices matter; they cannot be produced through the engine's own path, so the
test documents them rather than asserting them.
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
    valid = min(-(-SECONDS * 44100 // 4096) + HEADROOM, latent)
    count = 256 * latent

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    mask = [1] * len(ids) + [0] * (256 - len(ids))

    features = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                   "attention_mask": np.array([mask], np.int64)})[0]
    features_all = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                       "attention_mask": np.array([[1] * 256], np.int64)})[0]

    embedding = number.run(None, {"seconds": np.array([float(SECONDS)], np.float32)})[0]
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    cond_all = np.concatenate([features_all, embedding.reshape(1, 1, 768)], axis=1)
    global_embed = embedding.reshape(1, 768)

    latent_mask = np.array([[i < valid for i in range(latent)]], dtype=np.bool_)
    points = []
    for i in range(STEPS + 1):
        t_original = 1.0 - i / STEPS
        t_out = t_from_logsnr(END - t_original * (END - ANCHOR))
        points.append(np.float32(0.0) if t_original <= 0 else (np.float32(1.0) if t_original >= 1 else t_out))

    def loop(cond_tensor, noise_value=None):
        calls = 0
        x = ramp(count, calls).reshape(1, 256, latent) if noise_value is None else np.full((1, 256, latent), noise_value, np.float32)
        calls += 1
        local_add = np.zeros((1, 257, latent), np.float32)
        for step in range(STEPS):
            t_curr, t_next = points[step], points[step + 1]
            out = dit.run(None, {"x": x, "t": np.array([float(t_curr)], np.float32),
                                 "cross_attn_cond": cond_tensor, "global_embed": global_embed,
                                 "local_add_cond": local_add, "padding_mask": latent_mask})[0]
            denoised = x - t_curr * out
            noise = ramp(count, calls).reshape(1, 256, latent) if noise_value is None else np.full((1, 256, latent), noise_value, np.float32)
            calls += 1
            x = (np.float32(1.0) - t_next) * denoised + t_next * noise
        return x

    tail = np.repeat(latent_mask, 4096, axis=1)

    def finish(x):
        audio = decoder.run(None, {"latents": x})[0]
        clamped = np.clip(audio, -1.0, 1.0)
        return audio, clamped, clamped * tail

    audio, clamped, zeroed = finish(loop(cond))
    interleaved = zeroed[0].T.reshape(-1)
    print(f"=== seconds {SECONDS}, t_lat {latent}, valid {valid}, masked {latent - valid} ===")
    print(f"  final interleaved checksum: {checksum(interleaved)}")
    print(f"  first 4: {[round(float(v), 6) for v in interleaved[:4]]}")
    print(f"  length: {interleaved.size}")

    # Last valid latent position and the first masked one, in interleaved sample order.
    last_valid = valid - 1
    first_masked = valid
    print(f"  last valid position {last_valid} first sample: "
          f"{round(float(interleaved[last_valid * 4096 * 2]), 6)}")
    print(f"  first masked position {first_masked} first sample: "
          f"{round(float(interleaved[first_masked * 4096 * 2]), 6)}")
    print(f"  zeroed tail samples: {int(np.sum(tail[0] == 0))}")

    # Clamp case: constant noise makes the decoder output leave [-1, 1], so a clamped position is
    # observable as exactly +/-1 in the engine's output.
    raw2, clamped2, zeroed2 = finish(loop(cond, noise_value=200.0))
    inter2 = zeroed2[0].T.reshape(-1)
    print(f"\n=== clamp case (constant 200.0 noise), raw max abs {float(np.max(np.abs(raw2))):.4f} ===")
    print(f"  final interleaved checksum: {checksum(inter2)}")
    print(f"  first 4: {[round(float(v), 6) for v in inter2[:4]]}")
    exceed = np.where(np.abs(raw2[0, 0, :4096]) > 1.0)[0]
    idx = int(exceed[0])
    print(f"  first exceeding sample in channel 0: index {idx}, raw {round(float(raw2[0, 0, idx]), 6)}")
    print(f"  interleaved position of that sample: {idx * 2}")
    print(f"  engine value there: {round(float(inter2[idx * 2]), 6)}")
    exceed1 = np.where(np.abs(raw2[0, 1, :4096]) > 1.0)[0]
    idx1 = int(exceed1[0])
    print(f"  channel 1 first exceeding: index {idx1}, raw {round(float(raw2[0, 1, idx1]), 6)}, "
          f"engine {round(float(inter2[idx1 * 2 + 1]), 6)}")

    print("\n=== counter-goldens (documented, not assertable through the engine) ===")
    print(f"  all-ones attention mask: {checksum((np.clip(decoder.run(None, {'latents': loop(cond_all)})[0], -1, 1) * tail)[0].T.reshape(-1))}")
    print(f"  no clamp, tail zeroed  : {checksum((raw2 * tail)[0].T.reshape(-1))}")
    print(f"  clamp, no tail zeroing : {checksum(clamped2[0].T.reshape(-1))}")


if __name__ == "__main__":
    main()
