// wiki: music#schedule-and-sampler
namespace SharpAudio.Core.Services.Music;

/// <summary>
/// The pingpong sampler step and the padding mask, pure arithmetic with no ONNX dependency. The step is
/// `denoised = x - t * dit(x, t)` then `x = (1 - t_next) * denoised + t_next * noise`, float32
/// throughout so the C# result matches the Python reference bit-for-bit. CFG is disabled
/// (cfg_scale = 1.0), so there is no second branch.
/// </summary>
public static class MusicSampler
{
    /// <summary>float32 values from integer arithmetic only, so the Python reference produces the same
    /// bits. Used by the golden tests to feed a deterministic input.</summary>
    public static float[] Ramp(int count, int offset = 0)
    {
        var values = new float[count];
        for (var k = 0; k < count; k++)
        {
            var n = ((long)k * 7919 + 104729 + offset) % 1000003;
            values[k] = (float)(n / 1000003.0 * 0.08 - 0.04);
        }

        return values;
    }

    public static float[] Step(float[] x, float[] ditOutput, float t, float tNext, float[] noise)
    {
        var result = new float[x.Length];
        for (var i = 0; i < x.Length; i++)
        {
            var denoised = x[i] - t * ditOutput[i];
            result[i] = (1f - tNext) * denoised + tNext * noise[i];
        }

        return result;
    }

    /// <summary>True means the latent position is valid and kept by attention; False gates it to zero.
    /// The 64 memory tokens are always valid, so the mask covers only the latent positions.</summary>
    public static bool[] PaddingMask(int latentLength, int validPositions)
    {
        var mask = new bool[latentLength];
        for (var i = 0; i < latentLength; i++)
        {
            mask[i] = i < validPositions;
        }

        return mask;
    }
}
