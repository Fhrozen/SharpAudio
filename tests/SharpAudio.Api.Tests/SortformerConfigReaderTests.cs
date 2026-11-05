// wiki: testing#unit-tests
using SharpAudio.Core.Services.Diar;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Covers the checkpoint config reader with the real <c>model_config.yaml</c> embedded as a literal, so
/// no <c>.nemo</c> file is needed. The reader only takes keys from the blocks that own them, which is
/// what makes the duplicated dataset keys harmless, and preemphasis is a default because the checkpoint
/// config omits it.
/// </summary>
public sealed class SortformerConfigReaderTests
{
    private const string ConfigYaml = """
        sample_rate: 16000
        max_num_of_spks: 4
        train_ds:
          sample_rate: 16000
          num_spks: 4
          window_stride: 0.02
          subsampling_factor: 4
        preprocessor:
          _target_: nemo.collections.asr.modules.AudioToMelSpectrogramPreprocessor
          normalize: NA
          window_size: 0.025
          sample_rate: 16000
          window_stride: 0.01
          window: hann
          features: 128
          n_fft: 512
          frame_splicing: 1
          dither: 1.0e-05  # training-only
        sortformer_modules:
          num_spks: 4
          chunk_len: 188
        encoder:
          feat_in: 128
          n_layers: 17
          subsampling: dw_striding
          subsampling_factor: 8
          pos_emb_max_len: 5000
        """;

    [Fact]
    public void Parse_reads_the_blocks_that_own_each_key()
    {
        var config = SortformerConfigReader.Parse(ConfigYaml);

        Assert.Equal(16000, config.SampleRate);
        Assert.Equal(128, config.NMels);
        Assert.Equal(512, config.NFft);
        Assert.Equal(0.025, config.WindowSize);
        Assert.Equal(0.01, config.WindowStride);
        Assert.Equal("NA", config.Normalize);
        Assert.Equal(1e-05, config.Dither);
        Assert.Equal(8, config.SubsamplingFactor);
        Assert.Equal(5000, config.PosEmbMaxLen);
        Assert.Equal(4, config.NumSpks);
    }

    [Fact]
    public void Preemphasis_defaults_when_the_config_omits_it()
    {
        var config = SortformerConfigReader.Parse(ConfigYaml);
        Assert.Equal(0.97f, config.Preemphasis);

        var withPreemph = SortformerConfigReader.Parse("preprocessor:\n  preemph: 0.5\n");
        Assert.Equal(0.5f, withPreemph.Preemphasis);
    }

    [Fact]
    public void Derived_lengths_match_the_frontend_contract()
    {
        var config = SortformerConfigReader.Parse(ConfigYaml);

        Assert.Equal(160, config.HopLength);
        Assert.Equal(400, config.WinLength);
        Assert.Equal(80, config.FrameMs);
        Assert.Equal(40000, config.MaxMelFrames);
        Assert.Equal(400, config.MaxDurationSeconds);

        Assert.True(config.Frontend.CenterFrames);
        Assert.True(config.Frontend.CenterWindow);
        Assert.False(config.Frontend.PeriodicWindow);
    }
}
