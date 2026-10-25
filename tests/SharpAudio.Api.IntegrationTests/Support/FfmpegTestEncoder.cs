// wiki: testing#integration-tests
using System.Diagnostics;

namespace SharpAudio.Api.IntegrationTests.Support;

/// <summary>Test-only helper that encodes WAV bytes into another container/codec via ffmpeg -
/// the reverse direction of production's AudioFormatConverter - used to build real FLAC/MP3
/// fixtures for tests instead of shipping binary test assets.</summary>
public static class FfmpegTestEncoder
{
    public static async Task<byte[]> EncodeAsync(byte[] wavBytes, string format)
    {
        // M4A/MP4 muxers must rewrite the moov atom at the end of the file, so they cannot write to
        // a pipe. Writing the fixture to a temp file keeps every format encodable here.
        var outputPath = Path.GetTempFileName();

        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            ArgumentList = { "-hide_banner", "-loglevel", "error", "-y", "-i", "pipe:0", "-f", format, outputPath },
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true
        };

        try
        {
            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start ffmpeg.");

            var stderrTask = process.StandardError.ReadToEndAsync();

            try
            {
                await process.StandardInput.BaseStream.WriteAsync(wavBytes);
                await process.StandardInput.BaseStream.FlushAsync();
            }
            finally
            {
                process.StandardInput.Close();
            }

            var stderr = await stderrTask;
            await process.WaitForExitAsync();

            var output = File.Exists(outputPath) ? await File.ReadAllBytesAsync(outputPath) : Array.Empty<byte>();

            if (process.ExitCode != 0 || output.Length == 0)
            {
                throw new InvalidOperationException($"Test fixture encode to '{format}' failed: {stderr}");
            }

            return output;
        }
        finally
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }
}
