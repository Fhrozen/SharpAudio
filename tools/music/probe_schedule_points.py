"""Which schedule does the upstream sampler actually build?

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_schedule_points.py

`MusicSchedule.Logsnr` currently returns `steps` values, a straight line from the anchor (-6.2) to the
end (2.0). Upstream `build_schedule` builds `steps + 1` points from sigma_max=1 down to 0, shifts them
through LogSNRShift, and then forces the endpoints: `t_out = where(t_original <= 0, 0, t_out)`,
`t_out = where(t_original >= 1, 1, t_out)`, plus `t[0] = sigma_max` after the shift.

With rate 0 the shift is a straight line in logsnr, so the two readings agree on the interior shape but
not on the endpoints: the first value is forced to 1.0 and the last to 0.0, which is what makes the
first step see pure noise and the last step return the denoised latent unchanged. This prints both so
the committed golden values can be reconciled.
"""

import math

ANCHOR = -6.2
END = 2.0
STEPS = 8


def committed():
    """What MusicSchedule currently does: steps points, logsnr linspace(anchor, end), t = 1/(1+exp(logsnr/2))."""
    return [round(1.0 / (1.0 + math.exp((ANCHOR + i / (STEPS - 1) * (END - ANCHOR)) / 2.0)), 6)
            for i in range(STEPS)]


def build(points, formula):
    values = []
    for i in range(points):
        t_original = 1.0 - i / (points - 1)
        logsnr = END - t_original * (END - ANCHOR)
        t_out = formula(logsnr)
        # Upstream preserves the endpoints exactly, and re-asserts t[0] = sigma_max after the shift.
        if t_original <= 0:
            t_out = 0.0
        if t_original >= 1:
            t_out = 1.0
        values.append(round(t_out, 6))
    return values


def upstream():
    """Upstream LogSNRShift: t = sigmoid(-logsnr), so logsnr = log((1 - t) / t)."""
    return build(STEPS + 1, lambda l: 1.0 / (1.0 + math.exp(l)))


def committed_shape():
    """The committed exp(logsnr / 2) convention, i.e. logsnr = 2 * log((1 - t) / t), on the same
    steps + 1 points with the endpoints forced."""
    return build(STEPS + 1, lambda l: 1.0 / (1.0 + math.exp(l / 2.0)))


print(f"committed MusicSchedule.Logsnr (steps = {STEPS} points):")
print(" ", committed())
print("upstream build_schedule (steps + 1 points, endpoints forced):")
print(" ", upstream())
print("same points, committed exp(logsnr / 2) convention:")
print(" ", committed_shape())
print("interior values agree?", committed()[1:] == upstream()[1:-1])
print("first step pair upstream:", upstream()[0], "->", upstream()[1])
print("last step pair upstream:", upstream()[-2], "->", upstream()[-1])
print("last step pair committed:", committed()[-1], "-> 0 (no endpoint in the committed schedule)")
