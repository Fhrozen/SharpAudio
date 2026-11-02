"""What the committed engine test can assert about the decoder, given its live RandomNormalLike node.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_decoder_asserts.py

Asserts only properties the randomness cannot affect: output length, values inside [-1, 1], the zeroed
padded tail, and that clamping actually produced exactly +/-1 for an input that exceeds the range.
Run twice in separate processes to confirm the properties hold every time.
"""

import pathlib

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16
VALID = 13
CHANNELS = 2
RATIO = 4096


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def session(name):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    return ort.InferenceSession(str(BUNDLE / "onnx" / f"{name}.onnx"), sess_options=opts,
                                providers=["CPUExecutionProvider"])


def main():
    decoder = session("decoder_q4")
    mask = np.array([i < VALID for i in range(T_LAT)])

    for label, latents in (("ramp", ramp(256 * T_LAT).reshape(1, 256, T_LAT)),
                           ("constant 200", np.full((1, 256, T_LAT), 200.0, np.float32))):
        audio = decoder.run(None, {"latents": latents})[0]
        samples = np.zeros(CHANNELS * T_LAT * RATIO, np.float32)
        for pos in range(T_LAT):
            if not mask[pos]:
                continue
            for ch in range(CHANNELS):
                for off in range(RATIO):
                    samples[(pos * RATIO + off) * CHANNELS + ch] = np.clip(
                        audio[0, ch, pos * RATIO + off], -1.0, 1.0)

        zeros = int(np.sum(samples == 0.0))
        print(f"{label}: len {len(samples)}, in range {bool(np.all((samples >= -1) & (samples <= 1)))}, "
              f"zeros {zeros} (expected {(T_LAT - VALID) * RATIO * CHANNELS}), "
              f"has +1 {bool(np.any(samples == 1.0))}, has -1 {bool(np.any(samples == -1.0))}")


if __name__ == "__main__":
    main()
