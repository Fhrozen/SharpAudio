---
wiki: music
topic: Music generation — project layout, gRPC contract, domain model, worker scaffold, DI wiring
covers:
  - src/SharpAudio.Worker.Music/**
  - src/SharpAudio.Core/Protos/music.proto
  - src/SharpAudio.Core/Models/**
  - src/SharpAudio.Core/Contracts/**
  - src/SharpAudio.Core/Options/**
  - src/SharpAudio.Core/Services/**
sections:
  project-layout:
    - src/SharpAudio.Worker.Music/SharpAudio.Worker.Music.csproj
  grpc-contract:
    - src/SharpAudio.Core/Protos/music.proto
  domain-model-and-abstractions:
    - src/SharpAudio.Core/Models/MusicModelDefinition.cs
    - src/SharpAudio.Core/Models/MusicGenerationResult.cs
    - src/SharpAudio.Core/Contracts/MusicGenerationRequest.cs
    - src/SharpAudio.Core/Services/IMusicGenerator.cs
  worker-scaffold:
    - src/SharpAudio.Worker.Music/Program.cs
    - src/SharpAudio.Worker.Music/Services/WorkerMusicService.cs
  worker-process-and-di-wiring:
    - src/SharpAudio.Core/Options/MusicWorkerOptions.cs
    - src/SharpAudio.Core/Services/MusicWorkerProxyGenerator.cs
  schedule-and-sampler:
    - src/SharpAudio.Core/Services/Music/MusicSchedule.cs
    - src/SharpAudio.Core/Services/Music/MusicSampler.cs
  tokenizer:
    - src/SharpAudio.Core/Services/Music/GemmaBpeTokenizer.cs
updated: 2026-11-02
---

# SharpAudio Wiki — Music Generation

> Linked from [docs/LLM_WIKI.md](../LLM_WIKI.md). Music generation is a task family of its own: its
> own executable, its own gRPC service, its own port range and its own worker pool. The schedule, the
> sampler and the tokenizer are implemented; the engine, the endpoint and the worker `Generate` handler
> are a later phase.

## Project layout

`src/SharpAudio.Worker.Music/SharpAudio.Worker.Music.csproj` is a `Microsoft.NET.Sdk.Web` executable
with `Grpc.AspNetCore` and a `ProjectReference` to `SharpAudio.Core`, exactly like the TTS and ASR
worker projects. Contract, models and the worker bootstrap all come from Core; the project itself is
`Program.cs` plus one gRPC service.

The model is `lsb/stable-audio-3-small-music-onnx` (int4, four ONNX graphs), so a music model is a
directory of graphs rather than a single file — that is why `MusicModelDefinition.ModelPath` names the
bundle directory.

## gRPC contract

`src/SharpAudio.Core/Protos/music.proto` defines `service WorkerMusic` with `Generate` and the shared
`HealthCheck` from `common.proto`. Field numbers are append-only: `GenerateRequest` uses 1–3 for model
identity and 10–14 for generation parameters (prompt, negative prompt, duration, steps, seed), and
`GenerateResponse` uses 1–7. The pingpong sampler with 8 steps and no classifier-free guidance is the
default; output is 44.1 kHz stereo.

## Domain model and abstractions

`IMusicGenerator` is the task interface the API endpoint will depend on, so the endpoint can be built
before any engine exists. `MusicGenerationRequest` is the parsed JSON body, `MusicGenerationResult`
carries the audio plus the timings used for metrics, and `MusicModelDefinition` follows the same shape
as the ASR and TTS definitions.

## Worker scaffold

`Program.cs` parses the worker arguments with the music port range (50251) and runs `WorkerHost`, and
`WorkerMusicService` currently implements only `HealthCheck` — generation answers
`StatusCode.Unimplemented` until the sampler lands. The health check is real because the API needs a
live pool to route to: worker registration, port allocation and idle shutdown are all exercised by the
scaffold alone.

## Worker process and DI wiring

`MusicWorkerOptions` is the music config section: its own executable, its own port range (50251) and a
60 s startup timeout. Music is the only task where the *response* carries the bulk of the payload, so
`MaxReceiveMessageBytes` (100 MB) is the large limit and `MaxSendMessageBytes` stays at 10 MB.

`MusicWorkerProxyGenerator` resolves the keyed `WorkerProcessManager` and `WorkerChannelCache` for the
`music` key and calls `Generate` through the cached client with the usual single retry on
`Unavailable`. There is no in-process implementation to fall back to yet, so the proxy is the whole
path — `Enabled = false` is not a supported configuration for this task until an engine exists.

## Schedule and sampler

`MusicSchedule` is the logsnr-shift schedule from the bundle config: a straight line from the anchor
(-6.2) to the end (2.0) because `rate` is 0, converted to `t` with `1 / (1 + exp(logsnr / 2))`. `t` is
the raw noise fraction in [0,1], not the logsnr — the graph feeds its input straight into a sinusoidal
time embedding, so a logsnr would have to be converted first. `LatentLength` is the latent count the
duration implies, and the decoder audio length follows from the downsampling ratio.

`MusicSampler` is the pingpong step, `denoised = x - t * dit(x, t)` then
`x = (1 - t_next) * denoised + t_next * noise`, float32 throughout so the result matches the Python
reference bit-for-bit. CFG is disabled (`cfg_scale = 1.0`), so there is no second branch.
`PaddingMask` returns True for the positions attention keeps; the 64 memory tokens are always valid
because the graph hard-codes them, so the mask covers only the latent positions. `Ramp` is the
deterministic integer-formula input the golden tests feed, chosen because numpy's PCG64 cannot be
reproduced in C#. Golden values live in `tests/SharpAudio.Api.Tests/MusicScheduleGoldenTests.cs`,
`MusicSamplerGoldenTests.cs` and the gated `MusicEngineGoldenTests.cs`; the reference that produces them
is `tools/music/spike_golden_values.py`, which pins the session to one intra-op thread — without that
the reduction order changes the bits and the checksums are not reproducible from C#.

## Tokenizer

`GemmaBpeTokenizer` reads `tokenizer.json` from the bundle and implements `ITokenizer`, so the PnC and
music paths share one interface. A custom BPE is required because `Microsoft.ML.Tokenizers.BpeTokenizer`
has no byte fallback, and this vocab depends on it: bytes below 33 and most above 127 have no character
piece, so a byte only resolves through the `<0xNN>` hex table. Three rules the stock library cannot
reproduce, all verified against `tools/music/spike_tokenizer.py`:

- the `Replace` normalizer maps " " to ▁ *before* the `Split` pre-tokenizer, so nothing is left to split
  on and the whole normalized text is one sequence. Word grouping is recovered from the ▁ marker in the
  pieces, which is why `Encode` groups by it rather than by whitespace;
- greedy BPE takes the lowest-rank adjacent pair and applies it to *every* occurrence (`ignore_merges`
  is false), settled by `aa aa` → `[6499, 28811]`;
- `fuse_unk` never fires in practice, because every byte 0-255 has a hex piece.

The one divergence from the reference is input already made of vocab pieces (`▁ ` plus 25 markers),
which cannot occur in a prompt, so the committed test asserts only samples where the two agree. Golden
encodings are in the gated `GemmaBpeTokenizerGoldenTests.cs`; the reference that produces them is
`tools/music/spike_tokenizer.py`. No post_processor is applied — the graph's `input_ids` are the padded
256-token window, and `tokenizer.json` adds no special tokens.
