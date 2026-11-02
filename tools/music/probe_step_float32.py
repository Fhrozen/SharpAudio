"""Pingpong step checksum with float32 arithmetic throughout, matching the C# implementation.

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_step_float32.py

The committed test passes t and t_next as float32, so the reference must evaluate `1f - t_next` in
float32 too. Python floats are doubles, so `1.0 - 0.925137` is not the same as C#'s `1f - 0.925137f`.
This prints both so the committed value is the one C# actually produces.
"""

import hashlib

import numpy as np


def checksum(arr):
    return hashlib.sha256(np.ascontiguousarray(arr.astype(np.float32)).tobytes()).hexdigest()[:16]


def ramp(count, offset=0):
    return np.array([((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04
                     for k in range(count)], dtype=np.float32)


x = ramp(256 * 16)
out = ramp(256 * 16, 2)
noise = ramp(256 * 16, 1)

t = np.float32(0.5)
tn = np.float32(0.925137)
print(f"float32 t_next: {checksum((np.float32(1.0) - tn) * (x - t * out) + tn * noise)}")
print(f"double  t_next: {checksum((1.0 - 0.925137) * (x - t * out) + 0.925137 * noise)}")

tn2 = np.float32(0.98448)
print(f"real pair float32: {checksum((np.float32(1.0) - tn2) * (x - t * out) + tn2 * noise)}")
