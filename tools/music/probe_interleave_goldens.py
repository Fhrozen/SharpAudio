"""Deterministic checksums for the clamp/interleave step, so the committed test can assert it.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_interleave_goldens.py

The decoder itself is stochastic, so the committed test asserts the mapping on a deterministic input
(ramp, and a constant that forces clamping) and asserts only properties on the decoder's real output.
"""

import hashlib
import pathlib

import numpy as np

T_LAT = 16
VALID = 13
CHANNELS = 2
RATIO = 4096


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def build(audio):
    mask = [i < VALID for i in range(T_LAT)]
    samples = np.zeros(CHANNELS * T_LAT * RATIO, np.float32)
    for pos in range(T_LAT):
        if not mask[pos]:
            continue
        for ch in range(CHANNELS):
            for off in range(RATIO):
                samples[(pos * RATIO + off) * CHANNELS + ch] = np.clip(
                    audio[ch * T_LAT * RATIO + pos * RATIO + off], -1, 1)
    return samples


def main():
    for label, audio in (("ramp", ramp(CHANNELS * T_LAT * RATIO)),
                         ("constant 2.0", np.full(CHANNELS * T_LAT * RATIO, 2.0, np.float32)),
                         ("constant -2.0", np.full(CHANNELS * T_LAT * RATIO, -2.0, np.float32))):
        samples = build(audio)
        print(f"{label}: checksum {checksum(samples)}, zeros {int(np.sum(samples == 0))}, "
              f"at +1 {int(np.sum(samples == 1))}, at -1 {int(np.sum(samples == -1))}, "
              f"first 4 {[float(v) for v in samples[:4]]}")


if __name__ == "__main__":
    main()
