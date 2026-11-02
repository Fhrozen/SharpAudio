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
    - src/SharpAudio.Core/Contracts/MusicModelDefinitionResponse.cs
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
  engine:
    - src/SharpAudio.Core/Services/Music/StableAudioEngine.cs
    - src/SharpAudio.Core/Services/Music/MusicBundleConfig.cs
    - src/SharpAudio.Core/Services/Music/LatentNoiseSource.cs
  generator-and-pooling:
    - src/SharpAudio.Core/Services/Music/MusicEnginePool.cs
    - src/SharpAudio.Core/Services/Music/MusicGenerator.cs
    - src/SharpAudio.Core/Services/Music/MusicGeneratorRouter.cs
  worker-handler:
    - src/SharpAudio.Core/Services/Music/MusicWorkerHandler.cs
  model-catalog:
    - src/SharpAudio.Core/Services/Music/MusicModelCatalog.cs
  response-encoding:
    - src/SharpAudio.Core/Services/Music/MusicResponseEncoder.cs
updated: 2026-11-02
---

# SharpAudio Wiki — Music Generation

> Linked from [docs/LLM_WIKI.md](../LLM_WIKI.md). Music generation is a task family of its own: its
> own executable, its own gRPC service, its own port range and its own worker pool. The schedule, the
> sampler, the tokenizer, the engine, the model catalog, the generator/pool layer, the worker handler and
> the response encoder are implemented; the endpoint itself lives in
> [backend-architecture](backend-architecture.md#request-flow).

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
`GenerateResponse` uses 1–7. The proto is the wire shape only; the pipeline behind it is
[Worker handler](#worker-handler). The pingpong sampler with 8 steps and no classifier-free guidance is the
default; output is 44.1 kHz stereo.

## Domain model and abstractions

`IMusicGenerator` is the task interface the API endpoint will depend on, so the endpoint can be built
before any engine exists. `MusicGenerationRequest` is the parsed JSON body, `MusicGenerationResult`
carries the audio plus the timings used for metrics, and `MusicModelDefinition` follows the same shape
as the ASR and TTS definitions.

## Worker scaffold

`Program.cs` parses the worker arguments with the music port range (50251), binds
`MusicWorkerOptions` from the same config source the API uses, registers the catalog, the pool and the
in-process generator, and runs `WorkerHost`. `WorkerMusicService` is RPC dispatch on top of
[Worker handler](#worker-handler): it records activity for the idle monitor, calls the handler, and answers
`HealthCheck`. The service holds no policy of its own, so the worker executable stays thin and the pipeline
is testable without ONNX.

## Worker process and DI wiring

`MusicWorkerOptions` is the music config section: its own executable, its own port range (50251) and a
60 s startup timeout. Music is the only task where the *response* carries the bulk of the payload, so
`MaxReceiveMessageBytes` (100 MB) is the large limit and `MaxSendMessageBytes` stays at 10 MB. It also
holds the request policy — `DefaultDurationSeconds` (30), `MaxDurationSeconds` (384) and `MaxSteps` (64) —
resolved by `ResolveDurationSeconds`/`ResolveSteps`/`ResolveSeed`, so both routes apply the same rules.

`MusicWorkerProxyGenerator` resolves the keyed `WorkerProcessManager` and `WorkerChannelCache` for the
`music` key and calls `Generate` through the cached client with the usual single retry on
`Unavailable`. It is the router's fallback for engines no in-process handler claims, so worker mode is
still the whole path for the shipped model; `Enabled = false` now runs the in-process generator instead.

## Worker handler

`MusicWorkerHandler` is the music worker's request pipeline and lives in Core so it can be tested with a
fake catalog and generator: resolve the model name against the worker's own catalog, apply the same request
policy the in-process generator applies, run the generator, and map the result onto the proto response.
Re-resolving a value the proxy already resolved is idempotent, so a worker that receives raw values applies
the same policy and the two routes cannot disagree.

The handler does not own the engine pool, so `WorkerServiceBase` cannot know which model it is running;
`BuildHealthCheck` takes an optional report-only provider for exactly that, and the music service passes
`ActiveModelKey` through it. A provider does not change eviction — it only names the model in the health
response.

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
is `tools/music/spike_recapture.py`, which pins the session to one intra-op thread — without that
the reduction order changes the bits and the checksums are not reproducible from C#.

The schedule has `steps + 1` points and the endpoints are forced exactly, because the float rounding of
the shifted curve lands just inside them. `t` is the raw float32 cast of each point, not a 6-decimal
literal: rounding changes the float32 for points 1-6, so the graph goldens are captured from the
unrounded values, and `MusicScheduleGoldenTests` asserts separately that C#'s `Math.Exp` produces the
same float32 as numpy's for those points. `ValidPositions` is the effective length plus 53 positions of
headroom, clamped to the latent.

## Engine

`StableAudioEngine` wires the four graphs: tokenizer -> text encoder -> number conditioner -> DiT loop ->
decoder, returning interleaved stereo float at the bundle's sample rate. Three things the graph contract
forces:

- the text encoder implements learned padding inside the graph, so pad positions get a learned embedding
  rather than zeros. A real attention mask is required, and an all-ones mask produces a different
  conditioning tensor;
- the decoder has no Clip node, so the engine clamps to [-1, 1] itself;
- the padded latent tail decodes to garbage, so the engine zeroes it after decoding.

`MusicBundleConfig` reads the bundle's `config.json`, taking the ONNX file for each graph from the
manifest's `model` field rather than hardcoding it. `LatentNoiseSource` is injected so the golden tests
can feed a deterministic ramp keyed on the call index (call 0 is the initial latent, call k is the noise
for step k); production uses `SeededGaussian`, which is deterministic for a seed but cannot be parity-
checked against numpy.

The stages are public because the decoder graph contains a live `RandomNormalLike` node — its multiplier
initializer is nonzero, so the term is not a no-op — and repeated runs on the same session differ. The
committed test therefore asserts the three reproducible graphs stage by stage, the clamp/interleave
mapping on a deterministic input, and only the decoder properties its randomness cannot affect: output
length, values inside [-1, 1], and the zeroed padded tail. See
[docs/wiki/testing.md](testing.md#engine-golden-test).

## Generator and pooling

`MusicEnginePool` is the music `EnginePool<IMusicEngine>` with the engine factory; the key is
`"{engine}:{name}"` like every other pool. The tokenizer path is fixed (`tokenizer/tokenizer.json`) because
the bundle layout is fixed, and it matches the asset list the catalog declares.

`MusicGenerator` is the request boundary: it resolves duration/steps/seed against `MusicWorkerOptions`, then
runs the engine and encodes the interleaved float output with `WavAudioUtils.EncodeFloatAsWav`. Two things
that are easy to get wrong:

- clamping lives here, not in the engine, because it is request policy. The engine clamps to the number
  conditioner's own range, which is a different limit, so the generator applies the task cap first and the
  engine's range second, and the trim length matches what the engine actually produced;
- the engine returns the whole latent including the zeroed headroom, so the generator trims to the requested
  duration per channel. Upstream does the same with `cut_to_seconds_total`; without the trim a 10 s request
  returns the whole padded latent rather than 10 s.

`MusicGeneratorRouter` dispatches by `model.Engine` with a handler per engine plus an optional fallback, so
worker mode and in-process mode share one dispatch shape. Warmup routes exactly like a request. The router
cannot implement `IEngineWarmer<T>` through `IMusicGenerator` — the generator interface has no warmup — so it
resolves the warmer on the handler when the handler is one.

`WavAudioUtils.EncodeFloatAsWav` is the repo's first interleaved float-to-PCM16 writer; the existing
`EncodeMono16kWav` is the same loop with `channels = 1`. The generator's clamping and trim are asserted in
`tests/SharpAudio.Api.Tests/MusicGeneratorTests.cs`, which uses a fake engine so no ONNX is loaded.

## Model catalog

`MusicModelCatalog` follows the same shape as the ASR and PnC catalogs: `ModelCatalogBase<MusicModelDefinition>`
with a built-in default model and a `musicModels` section in `config.json` overriding it. The asset list is
deliberately exactly what an ORT session needs — each graph's `.onnx` plus the external `.data` files its
initializers reference, `config.json`, `tokenizer/tokenizer.json`, and the license texts. The `*_chunks.json`
manifests in the repo are not assets because nothing reads them at runtime (`MusicBundleConfig` derives the ONNX
file name from the manifest name, and `tools/music/probe_required_files.py` confirms every graph loads without
them). The license texts are assets because attribution ships with the bundle: `LICENSE.md`, `LICENSE_GEMMA.md`
and `NOTICE` are cached alongside the model so the terms travel with it. Startup prints the same notice (see
[backend-architecture](backend-architecture.md#request-flow)) and the full terms are in
[docs/MODELS.md](../MODELS.md#model-licensing).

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

## Response encoding

`MusicResponseEncoder` owns the answer to *which containers music can serve*, because that answer depends on
the image rather than on the request: WAV is always available, MP3 only when the `ffmpeg` binary is present.
The endpoint asks the encoder instead of deciding for itself, so an unsupported `response_format` is refused
before a generation runs rather than after ~30 s of inference. Availability is a `Func<bool>` supplied by
the caller, so a test can force it without a binary; the default probe asks `ffmpeg -encoders` for the MP3
encoder rather than for the binary, held in a `Lazy<bool>` so the subprocess runs once per process. That
distinction matters: the minimal build shipped in the image is LGPL-only, so it can decode MP3 but not encode
it, and a `-version` probe would report MP3 as promiseable on an image that then fails on the request.

MP3 encoding shells out to `ffmpeg -i pipe:0 -vn -acodec libmp3lame -f mp3 pipe:1`, draining stdout and
stderr before stdin so a large response cannot deadlock on a full pipe — the same order `FfmpegDecoder`
uses for the reverse direction. A nonzero exit or empty output is an `InvalidDataException`, not a silent
fallback to WAV, because a caller who asked for MP3 must be told the image cannot produce it.
`ContentTypeFor` maps container to media type (`audio/wav` / `audio/mpeg`) so the endpoint and the encoder
cannot disagree about what was served.
