"""Full pipeline golden values for the C# engine, run inside the spike image:

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/spike_engine_pipeline.py

Pins the four things the engine has to get right, in the order it runs them:

  1. the text encoder on a real prompt padded to 256 with a real attention mask. `padding_mode` is
     "learned", so pad positions are replaced by a learned embedding inside the graph rather than
     zeroed — the mask is what selects it, so the engine cannot pass an all-ones mask or zero the pad
     rows. The two checksums below are different, which is what proves the mask is load-bearing.
  2. the number conditioner, and the conditioning assembly: its (1,1,768) output is squeezed to
     (1,768) for global_embed and appended as token 257 to the (1,256,768) text features to make
     cross_attn_cond (1,257,768).
  3. local_add_cond, which is zeros for plain text-to-audio (the inpaint path is not implemented). Its
     dim is 257, the conditioning sequence length, not the latent length — the graph applies it through
     a Linear whose in_features is 257, so the engine must pass the conditioning shape, not a broadcast.
  4. the eight-step loop and the decoder, fed from the integer ramp rather than an RNG so the C# engine
     can reproduce the bits. numpy's PCG64 cannot be reproduced in C#, so an RNG-seeded run is not a
     usable golden; the engine's RNG is tested separately for determinism, not for exact values.

Every session is pinned to one intra-op thread, otherwise parallel reduction order changes the bits.
"""

import hashlib
import pathlib
import sys

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
MAX_LENGTH = 256
COND_SEQ = 257
COND_DIM = 768
IO_CHANNELS = 256
ANCHOR_LOGSNR = -6.2
LOGSNR_END = 2.0
STEPS = 8
HEADROOM_SECONDS = 5.0
PROMPT = "a piano and strings over a slow beat"
SECONDS = 10


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def t_from_logsnr(logsnr):
    """Upstream LogSNRShift: t = sigmoid(-logsnr), i.e. logsnr = log((1 - t) / t). The committed
    MusicSchedule uses exp(logsnr / 2), which is the v-diffusion alpha/sigma convention and gives a
    different t for the same logsnr — see probe_schedule_points.py."""
    return np.float32(round(1.0 / (1.0 + np.exp(logsnr)), 6))


def schedule(steps):
    """Upstream build_schedule: steps + 1 points from sigma_max = 1 down to 0, warped through logsnr,
    with the endpoints forced to 1.0 and 0.0."""
    values = []
    for i in range(steps + 1):
        t_original = 1.0 - i / steps
        t_out = t_from_logsnr(LOGSNR_END - t_original * (LOGSNR_END - ANCHOR_LOGSNR))
        if t_original <= 0:
            t_out = np.float32(0.0)
        if t_original >= 1:
            t_out = np.float32(1.0)
        values.append(t_out)
    return values


def t_lat(seconds):
    return -(-(seconds + 6) * 44100 // 8192) * 2


def valid_positions(seconds):
    """Upstream: effective length is the content itself (ceil(seconds * sr / downsampling_ratio)), then
    headroom_seconds of extra room, clamped to the latent length. Positions below that are valid."""
    effective = -(-int(seconds * 44100) // 4096)
    headroom = int(HEADROOM_SECONDS * 44100 / 4096)
    return min(effective + headroom, t_lat(seconds))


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
    dit = session("dit_q4")
    decoder = session("decoder_q4")
    number = session("number_conditioner")

    ids = sp.bpe(sp.normalize(PROMPT, state["normalizer"]), state["vocab"], state["merge_ranks"],
                 state["byte_fallback"], state["unk_id"], state["hex_pieces"])
    padded = ids + [state["pad_id"]] * (MAX_LENGTH - len(ids))
    mask = [1] * len(ids) + [0] * (MAX_LENGTH - len(ids))

    print(f"=== text encoder, prompt {PROMPT!r}, {len(ids)} tokens ===")
    features = text_enc.run(None, {
        "input_ids": np.array([padded], np.int64),
        "attention_mask": np.array([mask], np.int64),
    })[0]
    print(f"  real mask      : {checksum(features)}")
    print(f"  all-ones mask  : {checksum(text_enc.run(None, {
        'input_ids': np.array([padded], np.int64),
        'attention_mask': np.array([[1] * MAX_LENGTH], np.int64)})[0])}")
    print(f"  pad ids beyond prompt: {padded[len(ids):len(ids) + 3]}")

    print(f"\n=== number conditioner, seconds {SECONDS} ===")
    embedding = number.run(None, {"seconds": np.array([float(SECONDS)], np.float32)})[0]
    print(f"  embedding shape {embedding.shape}, checksum {checksum(embedding)}")
    global_embed = embedding.reshape(1, COND_DIM)
    print(f"  global_embed (squeezed) : {checksum(global_embed)}")

    cross_attn_cond = np.concatenate([features, embedding.reshape(1, 1, COND_DIM)], axis=1)
    print(f"  cross_attn_cond {cross_attn_cond.shape}: {checksum(cross_attn_cond)}")

    t = t_lat(SECONDS)
    valid = valid_positions(SECONDS)
    x = ramp(IO_CHANNELS * t).reshape(1, IO_CHANNELS, t)
    local_add = np.zeros((1, COND_SEQ, t), np.float32)
    mask = (np.arange(t) < valid).reshape(1, t)

    print(f"\n=== mask, t_lat {t}, valid {valid}, masked {t - valid} ===")
    print(f"  mask checksum: {checksum(mask.astype(np.uint8))}")
    for seconds in (10, 30, 384):
        print(f"  {seconds} s -> t_lat {t_lat(seconds)}, valid {valid_positions(seconds)}")

    print(f"\n=== loop, x = ramp, noise = ramp offset 1 ===")
    points = schedule(STEPS)
    print("  schedule:", [float(v) for v in points])
    noise = ramp(IO_CHANNELS * t, offset=1).reshape(1, IO_CHANNELS, t)
    for step in range(STEPS):
        t_curr = points[step]
        t_next = points[step + 1]
        out = dit.run(None, {
            "x": x,
            "t": np.array([float(t_curr)], np.float32),
            "cross_attn_cond": cross_attn_cond,
            "global_embed": global_embed,
            "local_add_cond": local_add,
            "padding_mask": mask,
        })[0]
        denoised = x - t_curr * out
        x = (np.float32(1.0) - t_next) * denoised + t_next * noise
        print(f"  step {step} t={float(t_curr):.6f} dit {checksum(out)} x {checksum(x)}")

    audio = decoder.run(None, {"latents": x})[0]
    print(f"\n=== decoder ===")
    print(f"  audio shape {audio.shape} (expected (1, 2, {t * 4096}))")
    print(f"  checksum before tail zeroing: {checksum(audio)}")
    print(f"  exceeds [-1, 1]: {bool(np.max(np.abs(audio)) > 1.0)} — the graph has no Clip node")
    clamped = np.clip(audio, -1.0, 1.0)
    print(f"  checksum after clamp: {checksum(clamped)}")
    audio_mask = np.repeat(mask, 4096)
    zeroed = clamped * audio_mask
    print(f"  checksum after clamp + tail zeroing: {checksum(zeroed)}")
    print(f"  first 4 samples: {[round(float(v), 6) for v in zeroed[0, 0, :4]]}")
    print(f"  zeroed tail length: {(t - valid) * 4096} samples")

    print("\n=== conditioning assembly, asserted by the C# test ===")
    print(f"  token 257 appended from the number conditioner: {checksum(cross_attn_cond[0, 256])}")
    print(f"  local_add_cond zeros shape (1, {COND_SEQ}, {t}): {checksum(local_add)}")


if __name__ == "__main__":
    main()
