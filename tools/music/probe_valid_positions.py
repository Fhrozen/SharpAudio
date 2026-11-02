"""Check the effective/valid position arithmetic the committed test asserts.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_valid_positions.py

Upstream: effective = ceil(seconds * sample_rate / downsampling_ratio), valid = min(effective +
headroom, latent). headroom = int(5.0 * 44100 / 4096) = 53.
"""

import hashlib
import math
import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
HEADROOM = int(5.0 * 44100 / 4096)


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def main():
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    decoder = ort.InferenceSession(str(BUNDLE / "onnx" / "decoder_q4.onnx"), sess_options=opts,
                                   providers=["CPUExecutionProvider"])

    print(f"headroom = {HEADROOM}")
    for seconds in (10, 30, 384):
        latent = -(-(seconds + 6) * 44100 // 8192) * 2
        effective = math.ceil(seconds * 44100 / 4096)
        valid = min(effective + HEADROOM, latent)
        print(f"  {seconds:3} s: latent {latent}, effective {effective}, valid {valid}, masked {latent - valid}")

    # t_lat 16 committed-test case: same valid/total ratio as the 10 s case (161/174 ~ 13/16).
    mask = np.array([[i < 13 for i in range(16)]], dtype=np.bool_)
    x = np.array([((k * 7919 + 104729) % 1000003) / 1000003.0 * 0.08 - 0.04 for k in range(256 * 16)],
                 dtype=np.float32).reshape(1, 256, 16)
    audio = decoder.run(None, {"latents": x})[0]
    clamped = np.clip(audio, -1.0, 1.0)
    tail = np.repeat(mask, 4096, axis=1)
    print(f"\n=== decoder at t_lat 16, ramp input, valid 13 ===")
    print(f"  raw     : {checksum(audio)}")
    print(f"  clamped : {checksum(clamped)}")
    print(f"  + tail  : {checksum(clamped * tail)}")
    print(f"  first 4 : {[round(float(v), 6) for v in (clamped * tail)[0, 0, :4]]}")
    print(f"  tail zeroed samples: {int(np.sum(tail[0] == 0))}")


if __name__ == "__main__":
    main()
