---
wiki: testing
topic: Test layout, gates and how to run tests
covers:
  - tests/**
sections:
  unit-tests:
    - tests/SharpAudio.Api.Tests/AsrModelCatalogTests.cs
    - tests/SharpAudio.Api.Tests/AsrTranscriberRouterTests.cs
    - tests/SharpAudio.Api.Tests/AudioDecoderTests.cs
    - tests/SharpAudio.Api.Tests/ByteRingBufferTests.cs
    - tests/SharpAudio.Api.Tests/DiarModelCatalogTests.cs
    - tests/SharpAudio.Api.Tests/DiarSegmenterTests.cs
    - tests/SharpAudio.Api.Tests/DiarWorkerHandlerTests.cs
    - tests/SharpAudio.Api.Tests/DiarizingTranscriberTests.cs
    - tests/SharpAudio.Api.Tests/EnginePoolTests.cs
    - tests/SharpAudio.Api.Tests/IdleTrackingAggregateTests.cs
    - tests/SharpAudio.Api.Tests/KokoroMetadataTests.cs
    - tests/SharpAudio.Api.Tests/LicenseShippingTests.cs
    - tests/SharpAudio.Api.Tests/ModelCacheTests.cs
    - tests/SharpAudio.Api.Tests/ModelCatalogTests.cs
    - tests/SharpAudio.Api.Tests/ModelWarmupServiceTests.cs
    - tests/SharpAudio.Api.Tests/MusicEndpointTests.cs
    - tests/SharpAudio.Api.Tests/MusicGeneratorTests.cs
    - tests/SharpAudio.Api.Tests/MusicModelCatalogTests.cs
    - tests/SharpAudio.Api.Tests/MusicResponseEncoderTests.cs
    - tests/SharpAudio.Api.Tests/MelFrontendGoldenTests.cs
    - tests/SharpAudio.Api.Tests/MusicSamplerGoldenTests.cs
    - tests/SharpAudio.Api.Tests/MusicScheduleGoldenTests.cs
    - tests/SharpAudio.Api.Tests/MusicWorkerHandlerTests.cs
    - tests/SharpAudio.Api.Tests/NemotronLanguagesTests.cs
    - tests/SharpAudio.Api.Tests/NemotronVocabularyTests.cs
    - tests/SharpAudio.Api.Tests/PncCollectorTests.cs
    - tests/SharpAudio.Api.Tests/PncConfigReaderTests.cs
    - tests/SharpAudio.Api.Tests/PncEngineTests.cs
    - tests/SharpAudio.Api.Tests/PncInputCleanerTests.cs
    - tests/SharpAudio.Api.Tests/PncModelCatalogTests.cs
    - tests/SharpAudio.Api.Tests/PncTextApplierTests.cs
    - tests/SharpAudio.Api.Tests/PncWindowPlannerTests.cs
    - tests/SharpAudio.Api.Tests/PunctuatingTranscriberTests.cs
    - tests/SharpAudio.Api.Tests/SegmentMergerTests.cs
    - tests/SharpAudio.Api.Tests/SentencePieceNormalizerTests.cs
    - tests/SharpAudio.Api.Tests/SpeakerMapperTests.cs
    - tests/SharpAudio.Api.Tests/ServerModeTests.cs
    - tests/SharpAudio.Api.Tests/SherpaOnnxTtsSynthesizerTests.cs
    - tests/SharpAudio.Api.Tests/SileroVadGateTests.cs
    - tests/SharpAudio.Api.Tests/SortformerConfigReaderTests.cs
    - tests/SharpAudio.Api.Tests/SortformerEngineTests.cs
    - tests/SharpAudio.Api.Tests/SileroVadProbabilitiesTests.cs
    - tests/SharpAudio.Api.Tests/SingleActiveEnginePoolTests.cs
    - tests/SharpAudio.Api.Tests/SpeechEndpointTests.cs
    - tests/SharpAudio.Api.Tests/TextSanitizerTests.cs
    - tests/SharpAudio.Api.Tests/UnigramSentencePieceTokenizerTests.cs
    - tests/SharpAudio.Api.Tests/VadEndpointerTests.cs
    - tests/SharpAudio.Api.Tests/VadSegmenterTests.cs
    - tests/SharpAudio.Api.Tests/VadSpanTranscriberTests.cs
    - tests/SharpAudio.Api.Tests/VadWindowStreamTests.cs
    - tests/SharpAudio.Api.Tests/WavAudioUtilsTests.cs
    - tests/SharpAudio.Api.Tests/WikiHeaderCoverageTests.cs
    - tests/SharpAudio.Api.Tests/WordTimingBuilderTests.cs
    - tests/SharpAudio.Api.Tests/WordTimingProtoRoundTripTests.cs
    - tests/SharpAudio.Api.Tests/WorkerArgumentParserTests.cs
    - tests/SharpAudio.Api.Tests/WorkerChannelCacheTests.cs
    - tests/SharpAudio.Api.Tests/WorkerHealthProbeTests.cs
    - tests/SharpAudio.Api.Tests/WorkerProcessManagerTests.cs
    - tests/SharpAudio.Api.Tests/WorkerServiceBaseTests.cs
    - tests/SharpAudio.Api.Tests/WorkerTaskOptionsTests.cs
    - tests/SharpAudio.Api.Tests/SharpAudio.Api.Tests.csproj
  benchmarks:
    - tests/SharpAudio.Api.Benchmarks/Program.cs
    - tests/SharpAudio.Api.Benchmarks/SharpAudio.Api.Benchmarks.csproj
  integration-tests:
    - tests/SharpAudio.Api.IntegrationTests/AudioFormatConverterTests.cs
    - tests/SharpAudio.Api.IntegrationTests/JapaneseConcurrencyTests.cs
    - tests/SharpAudio.Api.IntegrationTests/ModelHealthTests.cs
    - tests/SharpAudio.Api.IntegrationTests/SpeechSynthesisTests.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/AsrModelTestGate.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/MusicModelGate.cs
    - tests/SharpAudio.Api.IntegrationTests/SharpAudio.Api.IntegrationTests.csproj
    - tests/SharpAudio.Api.IntegrationTests/Support/AsrTestCorpus.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/DiarModelGate.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/FfmpegTestEncoder.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/FfmpegTestGate.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/PncModelTestGate.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/WavTestUtils.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/WordErrorRate.cs
    - tests/SharpAudio.Api.IntegrationTests/Support/WorkerAsrExecutableGate.cs
  circular-tts-asr-model-tests:
    - tests/SharpAudio.Api.IntegrationTests/AsrCircularTests.cs
  pnc-tokenizer-golden-test:
    - tests/SharpAudio.Api.IntegrationTests/PncTokenizerGoldenTests.cs
  pnc-multilingual-tokenizer-golden-test:
    - tests/SharpAudio.Api.IntegrationTests/PncMultilingualTokenizerGoldenTests.cs
  pnc-engine-golden-test:
    - tests/SharpAudio.Api.IntegrationTests/PncEngineGoldenTests.cs
  music-golden-tests:
    - tests/SharpAudio.Api.IntegrationTests/MusicEngineGoldenTests.cs
  music-endpoint-integration-test:
    - tests/SharpAudio.Api.IntegrationTests/MusicEndpointIntegrationTests.cs
  engine-golden-test:
    - tests/SharpAudio.Api.IntegrationTests/StableAudioEngineGoldenTests.cs
  gemma-bpe-tokenizer-golden-test:
    - tests/SharpAudio.Api.IntegrationTests/GemmaBpeTokenizerGoldenTests.cs
  sortformer-golden-tests:
    - tests/SharpAudio.Api.IntegrationTests/SortformerEngineGoldenTests.cs
    - tests/SharpAudio.Api.IntegrationTests/DiarSegmenterGoldenTests.cs
  diarization-pipeline-golden-test:
    - tests/SharpAudio.Api.IntegrationTests/DiarizationPipelineGoldenTests.cs
  running-tests:
    - tests/run-tests.sh
updated: 2026-11-06
---

# SharpAudio Wiki — Testing

> Linked from [docs/LLM_WIKI.md](../LLM_WIKI.md).

## Unit tests

- `tests/SharpAudio.Api.Tests`: unit tests (`ModelCatalogTests`, `KokoroMetadataTests`,
  `SherpaOnnxTtsSynthesizerTests`, `SpeechEndpointTests`, `TextSanitizerTests`,
  `AsrModelCatalogTests`, `AsrTranscriberRouterTests`, `NemotronLanguagesTests`,
  `NemotronVocabularyTests`, `SileroVadGateTests`, `ModelCacheTests`). The ASR router test instantiates the real
  `AsrTranscriberRouter`/`WhisperAsrTranscriber`/`NemotronAsrTranscriber` with a bogus model
  directory — no real weights needed, since each engine fails fast in a distinguishable way
  (Whisper's own `FileNotFoundException` vs. Nemotron's `InferenceSession` failing to open a
  missing `encoder.onnx`), which is enough to prove routing went to the right engine.
  `SileroVadGateTests` uses a fake `ISileroVadEngine` to unit-test the consecutive-silence gating
  policy without needing real Silero weights. `VadWindowStreamTests` covers the pure windowing logic
  (whole-buffer vs streaming carry-over, zero-padded flush, 32 ms frames at 8k/16k, `Reset`), and
  `SileroVadProbabilitiesTests` asserts whole-buffer and streaming agree through a fake engine —
  engine-level probability tests would need `silero_vad.onnx` and are gated. `VadSegmenterTests`
  covers the pure hysteresis/padding/gap-merge/min-duration policy with hand-written probability
  lists, so no weights are needed. `DiarSegmenterTests` covers the per-speaker column loop, the end clamp to
  the audio duration, the mean-argmax rule (including ties and out-of-window ranges) and `AssignSpeakers`
  with hand-written probability rows, so no weights are needed. `VadEndpointerTests` covers the pure trailing-silence policy
  (fires once per silence run, re-arms only when speech advances, `Force`, per-request override,
  `Reset`) with hand-written timelines. `SileroVadGateTests` additionally covers `LastChunkHadSpeech`, the
  per-chunk decision the streaming session feeds to the endpointer. `VadSpanTranscriberTests` covers span slicing, timestamp
  shifting, sequential segment ids across spans, clamping at the end of the audio and per-utterance
  `Reset` through a fake engine plus an injected span callback, so no weights are needed.
  `PncModelCatalogTests`, `PncTextApplierTests` and `PunctuatingTranscriberTests` cover the PnC
  wiring with a fake engine, catalog, model cache and engine pool, so no ONNX file is needed.
  `DiarModelCatalogTests` covers the diar catalog's default model, empty-name resolution and the
  `diarModels` config section. `DiarWorkerHandlerTests` covers the handler pipeline through a fake
  catalog, pool and engine: start order on the proto, the speaker-count cap (capped not rejected), the
  duration error, per-request override of the option cap, unknown model names, and the active key the
  health check reports. `DiarizingTranscriberTests` covers the decorator with fakes — speaker assignment,
  the no-op when `diarize` is off, an unknown model leaving the result undiarized, empty name using the
  catalog default, streaming pass-through, and that idle tracking and `Dispose` reach only the inner
  transcriber. `SpeakerMapperTests` covers the overlap rule itself: largest overlap wins, overlap summed
  across turns of one speaker, ties to the lower id, no overlap meaning no speaker, and touching turns
  not counting as overlap.
  `MusicScheduleGoldenTests` and `MusicSamplerGoldenTests` assert the music schedule and the pingpong
  step against constants captured from `tools/music/spike_golden_values.py`; they need no ONNX, so they
  run unconditionally (see [Music golden tests](#music-golden-tests)).
  `MelFrontendGoldenTests` asserts the shared log-mel frontend against SHA256 checksums captured from
  `tools/diar/mel_reference.py` for deterministic ramp inputs, so it needs no ONNX model and no audio
  fixture (the `unit-tests` container mounts neither `model-cache` nor `out_refs`). The reference
  reproduces NeMo's `FilterbankFeatures` and the librosa Slaney mel filterbank, evaluating in double and
  casting to float32 at the same points C# does, which is what makes the checksums exact rather than
  approximate — including signed zero, where numpy's `np.maximum` can produce `-0.0` and `Math.Max`
  produces `+0.0` (the reference canonicalises it with `+ 0.0`). See
  [asr-engines.md](asr-engines.md#mel-frontend).
  `ModelCacheTests` uses a fake `IHttpClientFactory` that counts `CreateClient` calls, so the cache
  is exercised without network: a fully warm cache never builds a client, a partial download is not
  recorded as ensured and is retried, and a model ensured once is answered from memory even after
  its files are removed (the documented trade-off of the fast path).
  `ModelWarmupServiceTests` runs `RunAsync` against a fake catalog, cache and warmer — no engine, no
  network, no host: every ensured model is warmed, engines are skipped when `WarmEngines` is off, a
  model whose ensure failed is never warmed and the pass keeps going, at most `WarmupConcurrency`
  models are prepared at the same time, and cancellation ends the pass without throwing.
  `MusicResponseEncoderTests` covers the format policy without a binary: WAV is always supported, MP3 only
  when the injected ffmpeg probe says so, WAV input is handed back unchanged (`Assert.Same`), a format the
  encoder can never serve is refused even when ffmpeg is present, and the media type matches the container.
  `MusicEndpointTests` covers the endpoint's boundary rules with stubs so no ONNX is loaded — prompt
  required, model must exist in the music catalog, format accepted only when the encoder can produce it (so
  the generator is never invoked for a refusal), the prompt is sanitized before the generator sees it, and
  `X-Attribution` carries the license notice, and `GET /api/music-models` answers JSON with the formats the
  injected probe reports. Its factory injects `SERVER_MODE` through `UseSetting`, which
  is the only way to influence a value `Program.cs` reads before `builder.Build()`; `ConfigureAppConfiguration`
  adds the source too late and the app still sees the environment. The route test is what keeps a music route
  registered by the music block: a route nested in another task's block is invisible in a music-only
  deployment, and `MapFallbackToFile` answers it with HTML 200 rather than a 404, so the failure looks like
  a successful response.
- `AudioDecoderTests` covers the decode path without ffmpeg, which is what makes the phase-7 gate
  reproducible on a machine that has no ffmpeg on PATH: the sniffer dispatch table (magic bytes win
  over the extension, and a magic block must be read whole before it can match), the mono/16-bit
  output contract for the managed decoder that needs no native library, the fast path returning the
  caller's buffer unchanged (`Assert.Same`), the registry preference order for each fallback mode
  (managed-first, ffmpeg-first, disabled), the documented default (`Managed` + `EggEncoder`),
  unsupported-format and corrupt-input errors, the AAC sample-rate gate (an out-of-table rate is
  declined so the registry can fall back, and a file whose descriptor cannot be read is not refused),
  and the converter's error mapping. `Library` selection
  itself lives in `Program.cs` and is not unit-tested, and the NAudio output contract needs libsndfile,
  so it is covered only by the gated integration tests.
- `WordTimingBuilderTests` covers the pure word-grouping policy with hand-written token lists: whitespace
  grouping keeps the token timings, special/whitespace-only tokens are skipped rather than becoming words,
  `FromTokens` returns empty when no token carries alignment, and the proportional fallback splits a segment
  span by character length deterministically (so a fake-token engine and a real one agree). No weights are
  needed. `WordTimingProtoRoundTripTests` covers the wire contract: segment + word fields survive
  `ToByteArray`/`ParseFrom`, `include_words` round-trips on the request, and `WordTimingMapping` leaves words
  empty when the request does not ask for them — the mapping lives in Core precisely so this is testable
  (worker executables are not referenceable from the test projects).
- `WikiHeaderCoverageTests` enforces the wiki-header convention described in
  [docs/LLM_WIKI.md](../LLM_WIKI.md): every mapped source file is owned by exactly one wiki file,
  every `sections:` entry points at a real heading, and each file's `// wiki:` header agrees with
  its `sections:` mapping. It parses the frontmatter line-by-line (no YAML dependency) and skips
  gracefully when `docs/wiki` isn't reachable from the test output directory.
- `ServerModeTests` covers `ServerMode.Parse` — the `SERVER_MODE` value that decides which worker
  tasks the API registers: the default (empty) is TTS only, each single value enables exactly one
  task, `both` is TTS+ASR, `all` is every task, and unknown values enable nothing.
- `WorkerTaskOptionsTests` covers the per-task defaults that `WorkerProcessManager` relies on:
  port ranges are disjoint across TTS, ASR, music and diarization, each task has its own executable
  path, message-size limits are chosen for each task's traffic direction (music receives prompts
  and sends audio, diarization the other way), and the music/diarization duration caps are the
  documented defaults.
- The worker infrastructure is covered by `WorkerArgumentParserTests` (the `--port` / `--model-key` /
  `--idle-timeout` contract, including defaults when a flag has no value), `WorkerChannelCacheTests`
  (one channel and one client per worker, rebuilt only on a respawn to a new port, and the retry that
  covers exactly `Unavailable`), `WorkerHealthProbeTests` (a probe that fails or hangs returns null
  rather than throwing, and the timeout must actually cancel the RPC), and `WorkerProcessManagerTests`
  (the `READY:{port}` handshake, worker reuse per model key, respawn after death, liveness after the
  process handle is released, and port release).
  The process tests run a stand-in shell executable that performs the handshake without loading a
  model, so they skip when the environment has no `/bin/sh`.
- `ByteRingBufferTests` also checks the shape that keeps per-chunk work constant: a steady-state chunk
  that fits the buffer must never reallocate the backing array, and growth is geometric rather than
  linear — the point of the buffer is that the old `GetRange(...).ToArray()` + `RemoveRange(...)`
  pattern allocated and shifted on every chunk.

## Integration tests

- `tests/SharpAudio.Api.IntegrationTests`: full-stack tests via Docker (`SpeechSynthesisTests`,
  `ModelHealthTests` — including a `SERVER_MODE`-aware `/api/server-info` check,
  `JapaneseConcurrencyTests`, `AudioFormatConverterTests` — round-trip for flac/mp3/ogg/opus/m4a plus
  the already-normalised fast path, gated on ffmpeg's presence). `Support/FfmpegTestEncoder.cs` encodes
  a generated sine WAV into each format; two things it learned the hard way: the M4A muxer is named
  `ipod` rather than `m4a`, and `ipod`/`mp4` cannot write to `pipe:1` ("muxer does not support non
  seekable output") because they must rewrite the `moov` atom at the end, so the encoder writes to a
  temp file with `-y` and reads it back. The m4a case is the one that exercises the fallback: its
  fixture is 16 kHz, so the managed decoder declines it and ffmpeg answers.

## Benchmarks

`tests/SharpAudio.Api.Benchmarks` is a BenchmarkDotNet console project (not a test project, so it is
not part of the default `all` run; `./tests/run-tests.sh benchmarks` runs it on demand, with
`BENCHMARK_FILTER` to narrow the selection). It measures the per-request hot paths that do **not** call a
model — WAV framing, VAD windowing, text sanitization, tokenizer encoding, the PnC window planner
and the pending-buffer shape — so regressions in allocation-heavy helpers are visible without
gpu/model access.

```bash
./dotnet.sh run --project tests/SharpAudio.Api.Benchmarks -c Release -- --filter '*'
```

Baseline numbers and the confirmed quadratic shape are recorded in the session notes; the point of
the harness is to re-measure after each refactor in the plan.

`AudioDecodeBenchmarks` is the exception to the "no model, no external process" rule: it exists to
decide whether managed decoders can replace the ffmpeg subprocess in `AudioFormatConverter`, so it
runs ffmpeg as the baseline and needs both ffmpeg and libsndfile (present in `Dockerfile.tests`).
When ffmpeg is missing the class is skipped by `FfmpegGate` rather than failing the run. Fixtures
are deterministic two-tone WAVs encoded to each format by ffmpeg, so results are comparable across
machines. `DECODE_VERIFY=1` runs a sample-parity pass instead of the benchmark: every managed
decoder is compared against ffmpeg's PCM for the same fixture, because speed alone is not enough —
a decoder that is fast but produces different samples changes ASR output. `--filter` needs a
wildcard (`AudioDecodeBenchmarks*`), and artifacts land in `BenchmarkDotNet.Artifacts/results` only
when that path is mounted into the container. Gate numbers and the decision are in
[FEATURES_PLAN.md](../plans/FEATURES_PLAN.md).

## Running tests

- Run: `dotnet test tests/SharpAudio.Api.Tests`, or `./tests/run-tests.sh all` /
  `docker compose -f docker-compose.test.yml up --abort-on-container-exit` for integration.
- Build: `./tests/run-tests.sh build` compiles the whole `SharpAudio.slnx` — Core, the API, every
  worker executable and the benchmark project — so a project that no test run covers still fails CI.
  `all` runs this build first, before the test categories.
- Frontend: `./tests/run-tests.sh frontend` runs pnpm install + `vue-tsc --noEmit` + `vite build`
  in `Dockerfile.frontend` (`node:24-alpine`), so no host node/pnpm is needed; `all` includes it.
  For a quick local check use `./frontend.sh install` then `./frontend.sh run typecheck` / `run build`.
  CI's `frontend` job runs the same three steps and `frontend/**` is in the workflow's `paths:` filter.
- Spike: `./tests/run-tests.sh spike [script.py]` runs a Python parity reference in `Dockerfile.spike`
  (`python:3.12-slim`, `spike` profile, so it is not part of `all`). `tools/` and `out_refs/` are mounted
  read-only; `--profile` is a global compose flag and must come before `run`. The spikes are what produce
  the golden constants the committed tests assert, so they run on demand rather than in CI.
- Resource ceiling: every service in `docker-compose.test.yml` shares an `x-limits` anchor — 12 CPU
  threads and 12 GB of RAM, with swap left free (`memswap_limit: -1`; `mem_limit` alone would cap swap
  at the same 12 GB). `cpus` is a quota, not an affinity mask, so a container still reports 16 cores and
  ONNX Runtime spawns 16 intra-op threads that are throttled to 12 — the engine has to set the thread
  count itself. The 12 GB cap is the binding constraint for the music golden tests, which load the whole
  `dit_q4` external-data bundle.
- Wiki convention: `WikiHeaderCoverageTests` checks that every mapped source file is owned by exactly
  one `docs/wiki/*.md` `sections:` entry, that every anchor is a real heading, and that each file's
  one-line `wiki:` header matches. Staleness of the `updated` date needs git history, so it is checked
  locally by `bash tools/wiki/wiki-check.sh` (`./tests/run-tests.sh wiki`); headers are regenerated by
  `bash tools/wiki/apply-headers.sh`. See [docs/LLM_WIKI.md](../LLM_WIKI.md).

## Circular TTS→ASR model tests
`tests/SharpAudio.Api.IntegrationTests/AsrCircularTests.cs` synthesizes real audio via Supertonic-3
(`test_text.md` corpus — short/long samples + a long multi-speaker conversation script) and feeds
it into Whisper/Nemotron via the real HTTP endpoints, checking transcription quality (word error
rate) and crash-resistance on long multi-chunk audio. **Opt-in only**: gated by
`AsrModelTestGate`/`ASR_MODEL_TESTS=1` env var (via `Xunit.SkippableFact`, shows as Skipped by
default — zero cost, no downloads, when not enabled) and tagged `[Trait("Category",
"AsrModelTests")]`; CI's `ci-tests.yml` explicitly excludes this category. Run locally with
`ASR_MODEL_TESTS=1 dotnet test ... --filter "Category=AsrModelTests"` or `./tests/run-tests.sh
asr-model-tests`. See
[docs/ASR_IMPLEMENTATION_HISTORY.md#phase-8](../ASR_IMPLEMENTATION_HISTORY.md#phase-8--tests) for
full design notes, including the real concurrency bug this suite found and fixed in `ModelCache`
(see below). Also covers non-WAV uploads (`Offline_NonWavUpload_TranscribesSuccessfully`) and VAD
(`Offline_NemotronWithVad_TranscribesWithoutCrashing`).

## PnC tokenizer golden test

`tests/SharpAudio.Api.IntegrationTests/PncTokenizerGoldenTests.cs` checks the C#
`UnigramSentencePieceTokenizer` against golden cases generated from the Python
reference (`tools/pnc/spike_tokenizer.py`). Gated by `Support/PncModelTestGate.cs`
(`PNC_TOKENIZER_MODEL` env var, skipped when unset) so the model file is not
committed. See [docs/wiki/pnc.md](pnc.md).

## PnC multilingual tokenizer golden test

`tests/SharpAudio.Api.IntegrationTests/PncMultilingualTokenizerGoldenTests.cs` checks the
rule-table normalization and the segmentation it feeds, against the Python reference for
`1-800-BAD-CODE/xlm-roberta_punctuation_fullstop_truecase`. Expectations come from
`tools/pnc/word_groups.py`. Gated by `Support/PncModelTestGate.cs` through
`PNC_MULTILINGUAL_MODEL` (the path of `sp.model`), skipped when unset, so the asset is not
committed. `docker-compose.test.yml` mounts `./out_refs` as `/refs` and passes the gate
variables through, so it runs with
`PNC_MULTILINGUAL_MODEL=/refs/xlm-roberta_punctuation_fullstop_truecase/sp.model
./tests/run-tests.sh integration`. See [docs/wiki/pnc.md](pnc.md#tokenizer).

## PnC engine golden test

`tests/SharpAudio.Api.IntegrationTests/PncEngineGoldenTests.cs` runs the whole PnC path —
catalog entry, `PncEnginePool`, tokenizer, `OnnxPncPredictor`, `PncCollector` — and compares
the output with the reference pipeline on the same text. The unit tests feed the collector fake
predictions, so this is the only test that exercises the ONNX predictor against real weights; it
found that the 2-D label tensors were being read with a single index and that padding the batch to
`MaxLength` changes the predictions for the real tokens.

Gated by `Support/PncModelTestGate.cs` through `PNC_MODEL_DIR`, the directory holding the
downloaded bundle (`config.yaml`, `.model`, `.onnx`), skipped when unset. `docker-compose.test.yml`
mounts `./model-cache` as `/cache` and `./out_refs` as `/refs`, and passes the gate variables through
with `${VAR:-}`, so `run-tests.sh` needs the variable set in the calling shell. Golden text is
ASR-shaped: the engine cleans its input before tokenizing, so the expectation is the reference run on
the cleaned text.

## Music golden tests

`tests/SharpAudio.Api.IntegrationTests/MusicEngineGoldenTests.cs` asserts the two sampler semantics the
C# engine depends on against the real DiT graph: `t` is the raw noise fraction (a counter-golden proves
it is not a logsnr), and `padding_mask` True means the position is kept. Gated by
`Support/MusicModelGate.cs` (`MUSIC_MODEL_DIR`, skipped when unset) so the bundle is not committed.
`MusicScheduleGoldenTests` and `MusicSamplerGoldenTests` assert the same constants for the pure
arithmetic, which needs no ONNX so they run unconditionally. See [docs/wiki/music.md](music.md#schedule-and-sampler).

## Engine golden test

`tests/SharpAudio.Api.IntegrationTests/StableAudioEngineGoldenTests.cs` asserts the engine stage by stage
through its own methods at t_lat 16 / valid 13 / seconds 10. Only the three graphs before the decoder are
asserted by checksum: the decoder has a live `RandomNormalLike` node whose multiplier initializer is
nonzero, so repeated runs on the same session differ. What is asserted about it is what its randomness
cannot affect — output length, values inside [-1, 1], and the zeroed padded tail — plus the clamp mapping
on a deterministic input, which is the same code path the engine uses on real decoder output. The noise
source is injected as a ramp keyed on the call index, since numpy's PCG64 cannot be reproduced in C#. See
[docs/wiki/music.md](music.md#engine).

## Music endpoint integration test

`tests/SharpAudio.Api.IntegrationTests/MusicEndpointIntegrationTests.cs` drives `POST /v1/audio/music`
end to end against the real bundle, so the answer is asserted by shape rather than checksum — the decoder
graph is stochastic, so two runs of the same prompt differ. What is asserted is what only the full path can
produce: a stereo 44.1 kHz PCM16 WAV whose data chunk is exactly the requested duration (the generator's
trim, not the padded latent), the metric headers plus the `X-Attribution` license header, and that a peak
above the silence floor proves real decoder samples survived. The MP3 case additionally needs ffmpeg, so it
is gated on `FfmpegTestGate` as well as the bundle. A full run is ~30 s, which is why it is gated by
`MusicModelGate` rather than part of the default run. The factory pins `SERVER_MODE` and turns off the music
worker so the request reaches the in-process engine in the container, and stubs the model cache to return the
bundle directory so nothing is downloaded. See [docs/wiki/music.md](music.md#response-encoding).

## Gemma BPE tokenizer golden test

`tests/SharpAudio.Api.IntegrationTests/GemmaBpeTokenizerGoldenTests.cs` asserts
`GemmaBpeTokenizer` against golden encodings produced by `tools/music/spike_tokenizer.py`, which checks
the same inputs against `tokenizers.Tokenizer.from_file` on every run. The cases pin the three rules a
stock BPE cannot reproduce: byte fallback resolving to a `<0xNN>` piece rather than `chr(byte)`, word
grouping recovered from the ▁ marker because the normalizer runs before the pre-tokenizer, and the
lowest-rank merge applying to every occurrence. Gated by `Support/MusicModelGate.cs` through
`MUSIC_MODEL_DIR`, so `tokenizer.json` is not committed. Only samples where the reference and plain
greedy BPE agree are asserted; they diverge on input already made of vocab pieces, which cannot occur
in a prompt. See [docs/wiki/music.md](music.md#tokenizer).

## Sortformer golden tests

`tests/SharpAudio.Api.IntegrationTests/SortformerEngineGoldenTests.cs` asserts the engine's own frontend
and graph path against the 60 s AMI fixture, gated by `Support/DiarModelGate.cs` through `DIAR_MODEL_DIR`
and `DIAR_TEST_WAV` so nothing is committed. The frontend checksum is exact against
`tools/diar/mel_reference.py`; the graph checksum is approximate because NeMo accumulates the filterbank
in float32 tensors while the reference and C# accumulate in double, which leaves ~1e-6 on the
probabilities. Both are captured with `IntraOpNumThreads = 1`, so the committed constants are
reproducible from C#. The second case feeds a ramp mel through the predictor to prove the transpose and
that `features_length` is the frame count rather than the band count.

`tests/SharpAudio.Api.IntegrationTests/DiarSegmenterGoldenTests.cs` runs the same gated fixture through the
segmenter. The 23-segment checksum is exact rather than approximate: the probabilities differ from NeMo's
torch run by ~1e-6, but every boundary sits far from the onset/offset thresholds, so the same segments
survive. The checksum is built with `F9` and `CultureInfo.InvariantCulture` so it is byte-identical to the
reference script that produced it. The second case asserts the mean-argmax speaker list, which is *not* a
no-op on the segmenter's own output — two short overlaps are reassigned to the speaker that dominates the
mean over the padded span. The reference transcript in `test_files/diar/ami_en2002d_2132.json` is not
asserted against, since the model's turn-taking differs from the human annotation on those overlaps. See
[docs/wiki/diarization.md](diarization.md#segmentation).

## Diarization pipeline golden test

`tests/SharpAudio.Api.IntegrationTests/DiarizationPipelineGoldenTests.cs` is the only test that runs
the gated fixture through the whole diar path at once — `DiarModelCatalog`, `DiarEnginePool`,
`DiarWorkerHandler`, `DiarSegmenter` and `SpeakerMapper` — rather than one stage in isolation, so it
is the test that would catch a stage being wired to the wrong one. Nothing is faked: the handler is
constructed with the real catalog and pool, and the request is built from the gate's model path and
fixture. Gated by `Support/DiarModelGate.cs` (`DIAR_MODEL_DIR`, `DIAR_TEST_WAV`), skipped when unset.

The first case asserts the 23-segment turn checksum `caf8708ec9a20a9f` and the pool key
`sortformer:diar-checkpoint`, i.e. that the handler resolves the model through the catalog and keeps
the engine it created. The second asserts that a transcript with exactly one segment per turn
reproduces the mean-argmax speakers (`922e7d14c9de95cd`), which cross-validates the mapper against the
segmenter golden. The third is the case the earlier tests cannot cover: seven spans that each cover
several turns, so the dominant speaker wins, and one span that falls in a gap between turns and so
keeps `-1` rather than inheriting a neighbour's id (`687c077ea6f1183b`, speakers
`[0, 0, 0, -1, 1, 1, 2]`). Checksums are built with `F9` and `CultureInfo.InvariantCulture` so they
are byte-identical to the reference run that produced them. See
[docs/wiki/diarization.md](diarization.md#speaker-mapping).

## ModelCache concurrent-download race
`ModelCache.EnsureModelAsync` serializes per-model downloads via a
`ConcurrentDictionary<string, SemaphoreSlim>` keyed by model name. Previously, a background
warmup service (`ModelWarmupService<T>`) racing an on-demand request for the
same not-yet-cached model could write the same asset file concurrently, corrupting it / causing
intermittent 500s — this affected TTS models too, not just ASR, it just hadn't been exercised
before the circular ASR tests were added.

The same method now memoizes the directory of a model that has been fully ensured once, so the
per-request path does not stat every asset again; `ModelCacheTests` pins that behaviour, including
that only *complete* ensures are memoized (a partial failure is retried) and that an HTTP client is
created only when something is actually missing.
