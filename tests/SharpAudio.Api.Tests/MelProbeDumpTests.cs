// wiki: testing#unit-tests
using SharpAudio.Core.Services;
using Xunit;

namespace SharpAudio.Api.Tests;

/// <summary>Temporary probe: dumps the C# filterbank so the Python reference can be matched.</summary>
public sealed class MelProbeDumpTests
{
    [Fact]
    public void Dump_filterbank()
    {
        var filterbank = MelSpectrogramExtractor.BuildMelFilterbank(128, 512, 16000);
        var lines = filterbank.Select(r => string.Join(" ", r.Select(v => v.ToString("R"))));
        File.WriteAllLines("/src/test-results/fb.txt", lines);
    }
}
