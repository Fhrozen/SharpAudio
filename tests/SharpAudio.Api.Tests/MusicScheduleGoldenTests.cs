// wiki: testing#unit-tests
using SharpAudio.Core.Services.Music;
using Xunit;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Golden parity for the pure music schedule. The constants come from the Python reference in
/// <c>tools/music/spike_golden_values.py</c>, run in the spike image — the only place the reference
/// can run, since nothing is installed on the host. Asserted to 6 decimals because the reference
/// prints rounded values: a bit-exact comparison would depend on C#'s <see cref="Math.Exp"/> agreeing
/// with numpy's, which is not guaranteed across platforms.
/// </summary>
public sealed class MusicScheduleGoldenTests
{
    private static readonly double[] GoldenT =
    [
        0.956893, 0.925137, 0.873091, 0.792959, 0.680733, 0.542752, 0.397885, 0.268941
    ];

    [Fact]
    public void Schedule_matches_the_reference_at_eight_steps()
    {
        for (var i = 0; i < GoldenT.Length; i++)
        {
            Assert.Equal(GoldenT[i], MusicSchedule.TFromLogsnr(MusicSchedule.Logsnr(i, 8)), 6);
        }
    }

    [Fact]
    public void Schedule_endpoints_are_the_configured_anchor_and_end()
    {
        Assert.Equal(MusicSchedule.AnchorLogsnr, MusicSchedule.Logsnr(0, 8), 6);
        Assert.Equal(MusicSchedule.LogsnrEnd, MusicSchedule.Logsnr(7, 8), 6);
    }

    [Fact]
    public void Schedule_is_a_straight_line_because_rate_is_zero()
    {
        var step = (MusicSchedule.LogsnrEnd - MusicSchedule.AnchorLogsnr) / 7;
        for (var i = 1; i < 8; i++)
        {
            Assert.Equal(MusicSchedule.Logsnr(i - 1, 8) + step, MusicSchedule.Logsnr(i, 8), 6);
        }
    }

    [Fact]
    public void T_decreases_monotonically_as_logsnr_increases()
    {
        for (var i = 1; i < 8; i++)
        {
            Assert.True(MusicSchedule.TFromLogsnr(MusicSchedule.Logsnr(i, 8)) <
                        MusicSchedule.TFromLogsnr(MusicSchedule.Logsnr(i - 1, 8)));
        }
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
}
