"""Does rounding the schedule to 6 decimals change the float32 value the graph sees?

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_schedule_rounding.py

The committed goldens are 6-decimal literals, and C# Math.Exp is not guaranteed bit-identical to numpy's.
If float32(raw) equals float32(round(raw, 6)) for every point, then a C# value that agrees with numpy at
the 7th decimal still produces the same float32, so the loop goldens are safe. If any point differs, the
test must round before casting.
"""

import numpy as np

ANCHOR, END, RATE, STEPS = -6.2, 2.0, 0.0, 8

for i in range(STEPS + 1):
    t_original = 1.0 - i / STEPS
    logsnr = END - t_original * (END - ANCHOR)
    raw = 1.0 / (1.0 + np.exp(logsnr))
    if t_original >= 1:
        raw = 1.0
    if t_original <= 0:
        raw = 0.0
    a = np.float32(raw)
    b = np.float32(round(raw, 6))
    print(f"step {i}: raw {raw:.17g}  f32(raw) {a!r}  f32(round6) {b!r}  same {a == b}")
