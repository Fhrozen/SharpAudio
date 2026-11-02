// wiki: testing#unit-tests
using SharpAudio.Core.Services.Music;
using Xunit;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Golden parity for the pure music schedule. The constants come from the Python reference in
/// <c>tools/music/spike_recapture.py</c>, run in the spike image — the only place the reference can run,
/// since nothing is installed on the host. Asserted to 6 decimals because the reference prints rounded
/// values: a bit-exact comparison would depend on C#'s <see cref="Math.Exp"/> agreeing with numpy's, which
/// is not guaranteed across platforms.
/// <para>
/// The schedule has <c>steps + 1</c> points and the endpoints are forced exactly, because the float
/// rounding of the shifted curve would otherwise land just inside them.
/// </para>
/// </summary>
public sealed class MusicScheduleGoldenTests
{
    private static readonly double[] GoldenT =
    [
        1.0, 0.994376, 0.984480, 0.957912, 0.890903, 0.745547, 0.512497, 0.273885, 0.0
    ];

    [Fact]
    public void Schedule_matches_the_reference_at_eight_steps()
    {
        var schedule = MusicSchedule.BuildSchedule(8);

        Assert.Equal(GoldenT.Length, schedule.Length);
        for (var i = 0; i < GoldenT.Length; i++)
        {
            Assert.Equal(GoldenT[i], schedule[i], 6);
        }
    }

    [Fact]
    public void Schedule_endpoints_are_forced_exactly()
    {
        var schedule = MusicSchedule.BuildSchedule(8);

        Assert.Equal(1.0, schedule[0]);
        Assert.Equal(0.0, schedule[^1]);

        // The unrounded curve lands just inside the endpoints, which is why they are forced.
        Assert.Equal(MusicSchedule.AnchorLogsnr, MusicSchedule.Logsnr(0, 8), 6);
        Assert.Equal(MusicSchedule.LogsnrEnd, MusicSchedule.Logsnr(8, 8), 6);
        Assert.NotEqual(1.0, MusicSchedule.TFromLogsnr(MusicSchedule.Logsnr(0, 8)));
        Assert.NotEqual(0.0, MusicSchedule.TFromLogsnr(MusicSchedule.Logsnr(8, 8)));
    }

    [Fact]
    public void Schedule_is_a_straight_line_in_logsnr_because_rate_is_zero()
    {
        var step = (MusicSchedule.LogsnrEnd - MusicSchedule.AnchorLogsnr) / 8;
        for (var i = 1; i <= 8; i++)
        {
            Assert.Equal(MusicSchedule.Logsnr(i - 1, 8) + step, MusicSchedule.Logsnr(i, 8), 6);
        }
    }

    [Fact]
    public void T_decreases_monotonically_as_logsnr_increases()
    {
        var schedule = MusicSchedule.BuildSchedule(8);
        for (var i = 1; i < schedule.Length; i++)
        {
            Assert.True(schedule[i] < schedule[i - 1]);
        }
    }

    /// <summary>
    /// The engine goldens in <c>StableAudioEngineGoldenTests</c> and <c>MusicEngineGoldenTests</c> are
    /// captured from the raw float32 cast of these points, not from the 6-decimal literals above. Rounding
    /// changes the float32 for points 1-6, so the engine's checksums only hold while C#'s
    /// <see cref="Math.Exp"/> produces the same float32 as numpy's here. Asserting it separately means a
    /// divergence names its own cause instead of failing a graph checksum.
    /// </summary>
    [Fact]
    public void Float32_cast_of_the_schedule_matches_the_reference_bits()
    {
        var numpy = new float[]
        {
            1.0f, 0.9943756f, 0.98448026f, 0.95791227f, 0.8909032f,
            0.74554664f, 0.5124974f, 0.273885f, 0.0f
        };

        Assert.Equal(numpy, MusicSchedule.BuildSchedule(8).Select(v => (float)v).ToArray());
    }

    [Theory]
    [InlineData(10, 174, 712704)]
    [InlineData(30, 388, 1589248)]
    [InlineData(384, 4200, 17203200)]
    public void Latent_length_matches_the_reference(int seconds, int expectedLatent, int expectedSamples)
    {
        Assert.Equal(expectedLatent, MusicSchedule.LatentLength(seconds));
        Assert.Equal(expectedSamples, MusicSchedule.LatentLength(seconds) * 4096);
    }

    [Theory]
    [InlineData(10, 108)]
    [InlineData(30, 323)]
    [InlineData(384, 4135)]
    public void Effective_positions_match_the_reference(int seconds, int expected)
    {
        Assert.Equal(expected, MusicSchedule.EffectivePositions(seconds));
    }

    [Theory]
    [InlineData(10, 161)]
    [InlineData(30, 376)]
    [InlineData(384, 4188)]
    public void Valid_positions_are_effective_plus_headroom_clamped_to_the_latent(int seconds, int expected)
    {
        Assert.Equal(expected, MusicSchedule.ValidPositions(seconds));
    }

    [Fact]
    public void Headroom_is_53_latent_positions()
    {
        // int(5.0 * 44100 / 4096); the reference truncates rather than rounds.
        Assert.Equal(53, (int)(MusicSchedule.HeadroomSeconds * MusicSchedule.SampleRate /
                                MusicSchedule.DownsamplingRatio));

        Assert.Equal(MusicSchedule.ValidPositions(10), MusicSchedule.EffectivePositions(10) + 53);

        // The clamp to the latent is a guard: latent - effective is about 64.6 positions, so headroom 53
        // never reaches it for a real duration.
        Assert.True(MusicSchedule.ValidPositions(384) <= MusicSchedule.LatentLength(384));
        Assert.True(MusicSchedule.ValidPositions(1) < MusicSchedule.LatentLength(1));
    }
}
