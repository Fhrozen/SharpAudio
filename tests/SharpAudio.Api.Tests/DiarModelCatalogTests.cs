// wiki: testing#unit-tests
using SharpAudio.Core.Services.Diar;

namespace SharpAudio.Api.Tests;

/// <summary>Diarization catalog defaults and the "diarModels" config section. The default name matters
/// more here than elsewhere: it is the cache directory the hosted checkpoint lives in, so it has to match
/// what the model cache resolves to.</summary>
public sealed class DiarModelCatalogTests
{
    [Fact]
    public void Default_catalog_contains_the_sortformer_checkpoint()
    {
        var catalog = new DiarModelCatalog();

        var models = catalog.GetSupportedModels();

        Assert.Single(models);
        Assert.Equal("diar-checkpoint", models.First().Name);
        Assert.Equal("sortformer", models.First().Engine);
    }

    [Fact]
    public void Default_model_declares_the_graph_file_and_the_speaker_limit()
    {
        var catalog = new DiarModelCatalog();

        Assert.True(catalog.TryGetModel("diar-checkpoint", out var model));
        Assert.Equal("sortformer_v2.onnx", model!.ModelPath);
        Assert.Equal(4, model.MaxSpeakers);
    }

    [Fact]
    public void Empty_model_name_returns_the_default_model()
    {
        var catalog = new DiarModelCatalog();

        Assert.True(catalog.TryGetModel("", out var model));
        Assert.Equal("diar-checkpoint", model!.Name);
    }

    [Fact]
    public void Unknown_model_name_is_not_found()
    {
        var catalog = new DiarModelCatalog();

        Assert.False(catalog.TryGetModel("does-not-exist", out var model));
        Assert.Null(model);
    }

    [Fact]
    public void Catalog_reads_diar_models_from_config_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "diar-catalog-test.json");
        File.WriteAllText(path, """
        {
          "diarModels": [
            {
              "name": "diar-de",
              "displayName": "Sortformer v2 German",
              "engine": "sortformer",
              "modelPath": "sortformer_v2_de.onnx",
              "maxSpeakers": 8,
              "assets": [{ "relativePath": "sortformer_v2_de.onnx", "url": "https://example.invalid/model.onnx" }]
            }
          ]
        }
        """);

        try
        {
            var catalog = new DiarModelCatalog(path);

            Assert.True(catalog.TryGetModel("diar-de", out var model));
            Assert.Equal("sortformer_v2_de.onnx", model!.ModelPath);
            Assert.Equal(8, model.MaxSpeakers);
            Assert.Contains(model.Assets, a => a.RelativePath == model.ModelPath);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
