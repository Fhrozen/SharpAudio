// wiki: asr-engines#universal-audio-input-format-support
using System.Buffers;
using System.Diagnostics;
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services.AudioDecoders;

/// <summary>
/// ffmpeg fallback decoder: the only backend that can demux containers the managed libraries cannot
/// (WebM/EBML, HE-AAC, WMA, exotic sample formats). Kept as a subprocess with pipes rather than
/// temp files, matching the <see cref="WorkerProcessManager"/> pattern used elsewhere.
/// </summary>
public sealed class FfmpegDecoder : IAudioDecoder
{
    private const int InitialBufferSize = 64 * 1024;

    private readonly AudioDecoderOptions _options;

    // Checked once per process: the fallback path needs to know whether ffmpeg exists before it can
    // report a useful error, and probing it per upload would cost more than the decode.
    private readonly Lazy<bool> _available;

    public FfmpegDecoder(AudioDecoderOptions options)
    {
        _options = options;
        _available = new Lazy<bool>(CheckAvailable);
    }

    public string Name => "ffmpeg";

    /// <summary>Empty means fallback for any format.</summary>
    public IReadOnlySet<string> SupportedFormats { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public bool CanDecode(ReadOnlySpan<byte> input, string? fileName) => _available.Value;

    public bool IsAvailable => _available.Value;

    public async Task<byte[]> DecodeAsync(byte[] inputBytes, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _options.FfmpegPath,
            ArgumentList = { "-hide_banner", "-loglevel", "error", "-i", "pipe:0", "-vn", "-ac", "1", "-acodec", "pcm_s16le", "-f", "wav", "pipe:1" },
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };

        if (!process.Start())
        {
            throw new InvalidOperationException("Failed to start ffmpeg for audio format conversion.");
        }

        // Start draining stdout/stderr before writing stdin, so a large input can't deadlock
        // against ffmpeg blocking on a full, unread output pipe.
        var stdoutTask = ReadAllBytesAsync(process.StandardOutput.BaseStream, cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.StandardInput.BaseStream.WriteAsync(inputBytes, cancellationToken);
            await process.StandardInput.BaseStream.FlushAsync(cancellationToken);
        }
        finally
        {
            process.StandardInput.Close();
        }

        var output = await stdoutTask;
        var stderr = await stderrTask;
        await process.WaitForExitAsync(cancellationToken);

        // A failed start is an environment problem; a failed run means the upload itself could not be
        // decoded, which the API reports as a bad request rather than a server error.
        if (process.ExitCode != 0 || output.Length == 0)
        {
            throw new InvalidDataException(
                $"Audio format conversion failed (ffmpeg exit code {process.ExitCode}): {stderr}");
        }

        FixWavHeaderSizes(output);
        return output;
    }

    private bool CheckAvailable()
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

            // Drain both streams so a process that writes to stderr can't block on a full pipe.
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

    /// <summary>ffmpeg can't seek on a stdout pipe, so it writes placeholder `0xFFFFFFFF` RIFF/data
    /// chunk sizes instead of the real ones - patch them now that the true length is known,
    /// otherwise WavAudioUtils' strict parser rejects the file as having no data.</summary>
    private static void FixWavHeaderSizes(byte[] wav)
    {
        if (wav.Length < 12)
        {
            return;
        }

        BitConverter.GetBytes(wav.Length - 8).CopyTo(wav, 4);

        var pos = 12;
        while (pos + 8 <= wav.Length)
        {
            var chunkId = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
            var chunkDataStart = pos + 8;

            if (chunkId == "data")
            {
                BitConverter.GetBytes(wav.Length - chunkDataStart).CopyTo(wav, pos + 4);
                return;
            }

            var declaredSize = BitConverter.ToUInt32(wav, pos + 4);
            if (declaredSize == uint.MaxValue || declaredSize == 0)
            {
                return; // can't safely walk past another chunk with an unknown/zero size
            }

            pos = chunkDataStart + (int)declaredSize + (int)(declaredSize % 2);
        }
    }

    /// <summary>Reads a stream into a pooled buffer that grows by doubling, so a large upload costs
    /// one final array instead of a MemoryStream buffer plus its <see cref="MemoryStream.ToArray"/> copy.</summary>
    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(InitialBufferSize);
        var length = 0;

        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken)) > 0)
            {
                length += read;
                if (length == buffer.Length)
                {
                    var grown = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                    buffer.AsSpan(0, length).CopyTo(grown);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = grown;
                }
            }

            return buffer.AsSpan(0, length).ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
