"""Can the decoder be made reproducible? Fresh sessions, one run each.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_decoder_seed.py

Within one process, repeated runs on the same session differ. If a *fresh* session's first run agrees
across processes, ORT seeds its RNG from a constant and a committed test could assert a checksum by
opening a new session. If not, the decoder is unseedable and the engine test must assert properties that
survive it: clamped positions land on exactly +/-1, masked positions on exactly 0.
"""

import hashlib
import pathlib
import sys

import numpy as np
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"
T_LAT = 16


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


def main():
    x = ramp(256 * T_LAT).reshape(1, 256, T_LAT)

    print("fresh session, one run each, same process:")
    for _ in range(3):
        opts = ort.SessionOptions()
        opts.intra_op_num_threads = 1
        session = ort.InferenceSession(str(BUNDLE / "onnx" / "decoder_q4.onnx"), sess_options=opts,
                                       providers=["CPUExecutionProvider"])
        print(f"  {checksum(session.run(None, {'latents': x})[0])}")

    print("same session, repeated runs:")
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    session = ort.InferenceSession(str(BUNDLE / "onnx" / "decoder_q4.onnx"), sess_options=opts,
                                   providers=["CPUExecutionProvider"])
    print(f"  {[checksum(session.run(None, {'latents': x})[0]) for _ in range(3)]}")


if __name__ == "__main__":
    main()
