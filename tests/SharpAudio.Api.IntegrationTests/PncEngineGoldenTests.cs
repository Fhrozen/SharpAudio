// wiki: testing#pnc-engine-golden-test
using SharpAudio.Api.IntegrationTests.Support;
using SharpAudio.Core.Services.Pnc;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for the whole PnC path — catalog entry, engine pool, tokenizer, ONNX predictor and
/// collector — against the outputs the reference pipeline produces for the same text. Expectations
/// come from <c>tools/pnc/spike_forward.py</c>, which applies the labels the way <c>punctuators</c>
/// does. Single-window inputs only, so the expectation is the reference itself rather than a second
/// implementation of the window planner.
/// Text is given as ASR output would be, because the engine cleans its input before tokenizing: the
/// expectation is the reference run on the cleaned text, not on the raw one.
/// </summary>
public sealed class PncEngineGoldenTests
{
    private static readonly (string Text, string Expected)[] Golden =
    [
        ("hello world the quick brown fox jumped over the lazy dog",
         "Hello world, the quick brown Fox jumped over the lazy dog."),
        ("i live in the u.s.a. and it is a radio comedy programme",
         "I live in the USA and it is a radio comedy programme."),
        ("mr smith went to washington dc on tuesday",
         "Mr. Smith went to Washington, D.C. on Tuesday."),
    ];

    [SkippableFact]
    public void Apply_matches_the_reference_pipeline()
    {
        var catalog = new PncModelCatalog();
        Assert.True(catalog.TryGetModel(string.Empty, out var model));
        Skip.IfNot(PncModelTestGate.IsBundleEnabled(model!), PncModelTestGate.BundleSkipReason);

        using var pool = new PncEnginePool();
        var engine = pool.GetOrCreateEngine(model!, PncModelTestGate.ModelDirectory!);

        foreach (var (text, expected) in Golden)
        {
            Assert.Equal(expected, string.Join(" ", engine.Apply(text)));
        }
    }
}
