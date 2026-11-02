// wiki: music#engine
namespace SharpAudio.Core.Services.Music;

/// <summary>
/// Latent noise for the sampler. Injected so the golden tests can supply a deterministic source: numpy's
/// PCG64 cannot be reproduced in C#, so a real Gaussian cannot be asserted by checksum. The committed
/// tests feed <see cref="MusicSampler.Ramp"/>; the production source is <see cref="SeededGaussian"/>,
/// which is deterministic for a given seed but not parity-checked against Python.
/// </summary>
public interface LatentNoiseSource
{
    /// <summary>Fill <paramref name="destination"/> with <paramref name="count"/> values. The engine calls
    /// this once for the initial latent and once per step, so a test can key its values on the call
    /// index.</summary>
    void Next(Span<float> destination);
}

/// <summary>Box-Muller over a seeded <see cref="Random"/>. Deterministic for a given seed, so the same
/// request reproduces; not bit-identical to numpy, which is why parity is asserted through an injected
/// source instead.</summary>
public sealed class SeededGaussian : LatentNoiseSource
{
    private readonly Random _random;

    public SeededGaussian(long seed) => _random = new Random((int)seed);

    public void Next(Span<float> destination)
    {
        for (var i = 0; i < destination.Length; i += 2)
        {
            var u1 = 1.0 - _random.NextDouble();
            var u2 = 1.0 - _random.NextDouble();
            var radius = Math.Sqrt(-2.0 * Math.Log(u1));
            var angle = 2.0 * Math.PI * u2;
            destination[i] = (float)(radius * Math.Cos(angle));
            if (i + 1 < destination.Length)
            {
                destination[i + 1] = (float)(radius * Math.Sin(angle));
            }
        }
    }
}
