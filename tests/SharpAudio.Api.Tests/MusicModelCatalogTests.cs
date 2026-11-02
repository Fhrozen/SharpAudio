// wiki: testing#unit-tests
using SharpAudio.Core.Services.Music;

namespace SharpAudio.Api.Tests;

public sealed class MusicModelCatalogTests
{
    [Fact]
    public void Default_catalog_contains_the_stable_audio_bundle()
    {
        var catalog = new MusicModelCatalog();

        var models = catalog.GetSupportedModels();

        Assert.Single(models);
        Assert.Equal("stable-audio-3-small-music", models.First().Name);
        Assert.Equal("stable-audio", models.First().Engine);
    }

    [Fact]
    public void Default_model_declares_the_files_a_session_needs()
    {
        var catalog = new MusicModelCatalog();

        Assert.True(catalog.TryGetModel("stable-audio-3-small-music", out var model));
        var relativePaths = model!.Assets.Select(a => a.RelativePath).ToArray();

        // The four graphs plus the external data each one references. The `*_chunks.json` manifests are
        // not read at runtime, so they are deliberately not assets.
        Assert.Contains("onnx/text_encoder_q4.onnx", relativePaths);
        Assert.Contains("onnx/dit_q4.onnx", relativePaths);
        Assert.Contains("onnx/decoder_q4.onnx", relativePaths);
        Assert.Contains("onnx/number_conditioner.onnx", relativePaths);
        Assert.Contains("onnx/dit_q4_chunk_0.data", relativePaths);
        // Every chunk a graph's initializers reference must be declared: the gate only checks declared
        // assets, so an omission passes the test and then fails on a real session load.
        Assert.Contains("onnx/text_encoder_q4_chunk_2.data", relativePaths);
        Assert.DoesNotContain("onnx/dit_q4_chunks.json", relativePaths);

        Assert.Contains("config.json", relativePaths);
        Assert.Contains("tokenizer/tokenizer.json", relativePaths);

        // Attribution ships with the bundle, so the license texts are part of what is cached.
        Assert.Contains("LICENSE.md", relativePaths);
        Assert.Contains("LICENSE_GEMMA.md", relativePaths);
        Assert.Contains("NOTICE", relativePaths);
    }

    [Fact]
    public void Every_asset_url_points_at_the_bundle_repo()
    {
        var catalog = new MusicModelCatalog();

        Assert.True(catalog.TryGetModel("stable-audio-3-small-music", out var model));

        Assert.All(model!.Assets, asset =>
        {
            Assert.StartsWith("https://huggingface.co/lsb/stable-audio-3-small-music-onnx/resolve/main/", asset.Url);
            Assert.EndsWith(asset.RelativePath, asset.Url);
        });
    }

    [Fact]
    public void Catalog_reads_music_models_from_config_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "music-catalog-test.json");
        File.WriteAllText(path, """
        {
          "musicModels": [
            {
              "name": "stable-audio-large",
              "engine": "stable-audio",
              "assets": [
                { "relativePath": "onnx/dit.onnx", "url": "https://example.invalid/onnx/dit.onnx" }
              ],
              "supportedLanguages": []
            }
          ]
        }
        """);

        try
        {
            var catalog = new MusicModelCatalog(path);

            Assert.True(catalog.TryGetModel("stable-audio-large", out var model));
            Assert.Equal("stable-audio", model!.Engine);
            Assert.Single(model.Assets);
            Assert.Equal("onnx/dit.onnx", model.Assets[0].RelativePath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Unknown_model_name_is_not_found()
    {
        var catalog = new MusicModelCatalog();

        Assert.False(catalog.TryGetModel("does-not-exist", out var model));
        Assert.Null(model);
    }
}
