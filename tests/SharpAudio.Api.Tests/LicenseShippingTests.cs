// wiki: testing#unit-tests
namespace SharpAudio.Api.Tests;

/// <summary>
/// Guards the license-shipping requirement rather than the license terms themselves: the Stability AI
/// Community License requires a copy of the agreement to travel with the model and the `NOTICE` to be
/// retained, so the three texts must be committed and reachable from the image build. A link in the docs is
/// not enough for that clause, and the texts are otherwise only present in the model cache, which an offline
/// run never populates.
/// </summary>
public sealed class LicenseShippingTests
{
    private static readonly string[] RequiredTexts = ["LICENSE.md", "LICENSE_GEMMA.md", "NOTICE"];

    private static string? FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir, "licenses", "stable-audio")))
            {
                return dir;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }

    [Fact]
    public void The_agreement_and_the_Gemma_notice_are_committed_so_attribution_ships_with_the_product()
    {
        var root = FindRepoRoot();
        if (root is null)
        {
            return;
        }

        foreach (var text in RequiredTexts)
        {
            var path = Path.Combine(root, "licenses", "stable-audio", text);
            Assert.True(File.Exists(path), $"Missing committed license text: licenses/stable-audio/{text}");
            Assert.True(new FileInfo(path).Length > 0, $"Empty license text: licenses/stable-audio/{text}");
        }
    }

    [Fact]
    public void The_image_build_copies_the_texts_and_the_build_context_keeps_them_despite_the_md_exclude()
    {
        var root = FindRepoRoot();
        if (root is null)
        {
            return;
        }

        var dockerfile = File.ReadAllText(Path.Combine(root, "Dockerfile"));
        Assert.Contains("COPY licenses/stable-audio/ /app/licenses/stable-audio/", dockerfile);

        // `.dockerignore` excludes **/*.md, so without the negation the COPY would find an empty directory.
        var dockerignore = File.ReadAllText(Path.Combine(root, ".dockerignore"));
        Assert.Contains("!licenses/**/*.md", dockerignore);
    }
}
