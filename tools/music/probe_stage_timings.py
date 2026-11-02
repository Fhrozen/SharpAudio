"""Stage timings, to decide what a committed engine test can afford.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_stage_timings.py
"""

import pathlib
import sys
import time

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
PROMPT = "a piano and strings over a slow beat"


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def session(name):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    return ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                providers=["CPUExecutionProvider"])


def main():
    sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
    import spike_tokenizer as sp

    state = sp.load()

    t0 = time.time()
    text_enc = session("text_encoder_q4")
    number = session("number_conditioner")
    dit = session("dit_q4")
    decoder = session("decoder_q4")
    print(f"session load: {time.time() - t0:.1f} s")

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (256 - len(ids))
    mask = [1] * len(ids) + [0] * (256 - len(ids))

    t0 = time.time()
    features = text_enc.run(None, {"input_ids": np.array([padded], np.int64),
                                   "attention_mask": np.array([mask], np.int64)})[0]
    print(f"text encoder: {time.time() - t0:.2f} s")

    t0 = time.time()
    embedding = number.run(None, {"seconds": np.array([1.0], np.float32)})[0]
    print(f"number conditioner: {time.time() - t0:.2f} s")
    cond = np.concatenate([features, embedding.reshape(1, 1, 768)], axis=1)
    global_embed = embedding.reshape(1, 768)

    for latent in (16, 76):
        count = 256 * latent
        valid = min(-(-1 * 44100 // 4096) + int(5.0 * 44100 / 4096), latent) if latent == 76 else 13
        latent_mask = np.array([[i < valid for i in range(latent)]], dtype=np.bool_)
        x = ramp(count).reshape(1, 256, latent)
        local_add = np.zeros((1, 257, latent), np.float32)

        t0 = time.time()
        for step in range(8):
            t_curr = 1.0 - step / 8
            t_next = 1.0 - (step + 1) / 8
            out = dit.run(None, {"x": x, "t": np.array([t_curr], np.float32),
                                 "cross_attn_cond": cond, "global_embed": global_embed,
                                 "local_add_cond": local_add, "padding_mask": latent_mask})[0]
            denoised = x - t_curr * out
            x = (1.0 - t_next) * denoised + t_next * ramp(count, step + 1).reshape(1, 256, latent)
        loop = time.time() - t0

        t0 = time.time()
        audio = decoder.run(None, {"latents": x})[0]
        print(f"t_lat {latent}: loop {loop:.2f} s, decoder {time.time() - t0:.2f} s, valid {valid}")


if __name__ == "__main__":
    main()
