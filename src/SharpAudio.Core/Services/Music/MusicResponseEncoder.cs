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
    private const string Mp3EncoderName = "libmp3lame";

    private readonly AudioDecoderOptions _options;
    private readonly Lazy<bool> _ffmpegAvailable;
    private readonly Func<bool> _isAvailable;

    /// <summary><paramref name="isAvailable"/> is the encoder probe. It is a parameter rather than a
    /// hardcoded check so a test can assert the format policy without the binary; the default is a
    /// <c>-encoders</c> probe evaluated once per process. It asks for the encoder rather than the binary,
    /// because the minimal build shipped in the image is LGPL-only and can decode MP3 but not encode it —
    /// reporting MP3 as available there would promise a format the process then fails on.</summary>
    public MusicResponseEncoder(AudioDecoderOptions options, Func<bool>? isAvailable = null)
    {
        _options = options;
        _ffmpegAvailable = new Lazy<bool>(CheckMp3EncoderAvailable);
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

    private bool CheckMp3EncoderAvailable()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _options.FfmpegPath,
                ArgumentList = { "-hide_banner", "-encoders" },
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

            // The encoder list is what decides, not the binary: an LGPL-only build lists no MP3 encoder
            // even though it can decode MP3, so a plain presence check would promise a format the process
            // then fails on.
            return process.ExitCode == 0 && HasMp3Encoder(stdoutTask.Result);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Reads an <c>ffmpeg -encoders</c> listing for the MP3 encoder. Split out so the rule is
    /// assertable without the binary: the minimal build shipped in the image is LGPL-only, so it lists no
    /// MP3 encoder even though it decodes MP3.</summary>
    public static bool HasMp3Encoder(string encodersOutput) =>
        encodersOutput.Contains(Mp3EncoderName, StringComparison.OrdinalIgnoreCase);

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
