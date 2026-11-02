// wiki: music#response-encoding
using System.Diagnostics;
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services.Music;

/// <summary>
/// Turns the generator's PCM16 WAV into the container the request asked for. WAV is always available
/// because it is what the generator produces; MP3 needs ffmpeg, so the encoder owns the answer to
/// "which formats can music serve" rather than the endpoint guessing, and the availability probe is
/// injectable so the format policy is testable on a host without ffmpeg.
/// </summary>
public sealed class MusicResponseEncoder
{
    private const string WavFormat = "wav";
    private const string Mp3Format = "mp3";

    private readonly AudioDecoderOptions _options;
    private readonly Lazy<bool> _ffmpegAvailable;
    private readonly Func<bool> _isAvailable;

    /// <summary><paramref name="isAvailable"/> is the ffmpeg probe. It is a parameter rather than a
    /// hardcoded check so a test can assert the format policy without the binary; the default is the
    /// same <c>-version</c> probe the ffmpeg decoder uses, evaluated once per process.</summary>
    public MusicResponseEncoder(AudioDecoderOptions options, Func<bool>? isAvailable = null)
    {
        _options = options;
        _ffmpegAvailable = new Lazy<bool>(CheckFfmpegAvailable);
        _isAvailable = isAvailable ?? (() => _ffmpegAvailable.Value);
    }

    /// <summary>Formats this encoder can serve right now, i.e. what the endpoint reports as acceptable.</summary>
    public IReadOnlySet<string> SupportedFormats =>
        _isAvailable() ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { WavFormat, Mp3Format }
                       : new HashSet<string>(StringComparer.OrdinalIgnoreCase) { WavFormat };

    /// <summary>Encode <paramref name="wavBytes"/> into <paramref name="format"/>. The caller must have
    /// checked <see cref="SupportedFormats"/> first; an unavailable format is a bad request, not a
    /// server error, so this throws rather than silently falling back to WAV.</summary>
    public async Task<byte[]> EncodeAsync(byte[] wavBytes, string format, CancellationToken cancellationToken)
    {
        if (string.Equals(format, WavFormat, StringComparison.OrdinalIgnoreCase))
        {
            return wavBytes;
        }

        if (!string.Equals(format, Mp3Format, StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException($"Music cannot be served as '{format}'.");
        }

        if (!_isAvailable())
        {
            throw new NotSupportedException("MP3 needs ffmpeg, which is not available in this image.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = _options.FfmpegPath,
            ArgumentList = { "-hide_banner", "-loglevel", "error", "-i", "pipe:0", "-vn", "-acodec", "libmp3lame", "-f", "mp3", "pipe:1" },
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException("Failed to start ffmpeg for music encoding.");
        }

        // Drain stdout/stderr before writing stdin, as the decoder does: a large input can otherwise
        // deadlock against ffmpeg blocking on a full, unread output pipe.
        var stdoutTask = ReadAllBytesAsync(process.StandardOutput.BaseStream, cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.StandardInput.BaseStream.WriteAsync(wavBytes, cancellationToken);
            await process.StandardInput.BaseStream.FlushAsync(cancellationToken);
        }
        finally
        {
            process.StandardInput.Close();
        }

        var output = await stdoutTask;
        var stderr = await stderrTask;
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0 || output.Length == 0)
        {
            throw new InvalidDataException($"Music encoding failed (ffmpeg exit code {process.ExitCode}): {stderr}");
        }

        return output;
    }

    public static string ContentTypeFor(string format) =>
        format.ToLowerInvariant() switch
        {
            WavFormat => "audio/wav",
            Mp3Format => "audio/mpeg",
            _ => "application/octet-stream",
        };

    private bool CheckFfmpegAvailable()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _options.FfmpegPath,
                ArgumentList = { "-version" },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                return false;
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken: CancellationToken.None);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken: CancellationToken.None);
            if (!process.WaitForExit(5000))
            {
                process.Kill();
                return false;
            }

            return process.ExitCode == 0 && !stdoutTask.Result.Contains("not found", StringComparison.OrdinalIgnoreCase);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
