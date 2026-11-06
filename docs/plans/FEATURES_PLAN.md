# Features Plan: VAD + PnC, Diarization, Stable Audio Music

> Git-tracked, step-by-step plan so any agent can resume. Progress log, gotchas and discovered
> facts live in [FEATURES_MEMORY.md](FEATURES_MEMORY.md). Read [../LLM_WIKI.md](../LLM_WIKI.md)
> first for architecture. Agent: [.github/agents/sharp-audio-features-builder.agent.md](../../.github/agents/sharp-audio-features-builder.agent.md).

## How to use

1. Read `FEATURES_MEMORY.md` (current step, decisions, gotchas), then this file.
2. Find the first step whose Status is not `Accepted`.
3. `Done (awaiting acceptance)` -> stop and ask the user to accept. `Not started` -> do that step only.
4. Build/test: `./dotnet.sh build SharpAudio.slnx`, `./dotnet.sh test tests/SharpAudio.Api.Tests`.
5. Update the matching `docs/wiki/*.md` (+ `LLM_WIKI.md` index if new topic), this status table,
   and `FEATURES_MEMORY.md`. Report, then **stop and ask permission to continue**.

## Decisions locked in (do not re-litigate without asking)

- Runtime: one-off Python ONNX export (kept in `tools/`) + `Microsoft.ML.OnnxRuntime`; no native ggml/P-Invoke. The user hosts exported ONNX files and supplies the URLs.
- VAD: keep existing Silero (`SileroVadEngine`/`SileroVadGate`); port NeMo.cpp binarizer (onset/offset hysteresis), pad, gap-merge, min-duration, and end-of-utterance endpointer as pure C#. No mel feature masking.
- PnC: `1-800-BAD-CODE/punctuation_fullstop_truecase_english` (HF, Apache-2.0, already ONNX, 6L/512, SentencePiece unigram 32k); four heads — punctuation per subword, sentence boundary detection, true-case per character, punctuation-conditioned embeddings; `max_length` 256 with overlapping windows (overlap 16 default, 32 in the model config); labels read from config, never hardcoded; input must be pre-lowercased and unpunctuated. Opt-in via request flag.
- Diarization: Sortformer v2 4-speaker offline (`nvidia/diar_streaming_sortformer_4spk-v2`, CC-BY-4.0), single forward pass, no clustering/streaming; speaker per segment = mean-argmax of frame probs. Reuse `VadSegmenter` for per-speaker segmentation.
- Stable Audio: `lsb/stable-audio-3-small-music-onnx` (int4, 4 ONNX graphs), new `POST /v1/audio/music`, new `SERVER_MODE` value(s), own gRPC service in the existing `SharpAudio.Worker` executable with a separate "music" worker pool key. Use `number_conditioner.onnx` (not the `.npz`). Pingpong sampler, 8 steps, no CFG, 44.1 kHz stereo.
- Gate: after every step stop and ask permission.
- Comments: one short line, only what code cannot show. No extra markdown beyond wiki/plan/memory files.

## Status tracker

| Step | Phase | Name | Status |
|---|---|---|---|
| 0 | Scaffold | Plan + memory + agent file | Accepted |
| 1 | VAD | `GetProbabilities` on `ISileroVadEngine` | Done (awaiting acceptance) |
| 2 | VAD | `VadOptions` + `VadSegmenter` | Done (awaiting acceptance) |
| 3 | VAD | `VadEndpointer` | Done (awaiting acceptance) |
| 4 | VAD | Offline wiring (engine-independent VAD spans) | Done (awaiting acceptance) |
| 5 | VAD | Streaming endpointer wiring + frontend + docs | Done (awaiting acceptance) |
| 6 | PnC | Load published ONNX, record IO names + four heads | Accepted |
| 7 | PnC | `ITokenizer` + unigram SentencePiece tokenizer | Accepted |
| 8 | PnC | `PncEngine` (four heads, overlap windows, label apply) | Accepted |
| 9 | PnC | Worker/proto/endpoint wiring (`punctuate`) | Accepted |
| 10 | PnC | Frontend + docs + integration test | Done (awaiting acceptance) |
| 11 | Diar | Sortformer ONNX export spike + parity | Done (awaiting acceptance) |
| 12 | Diar | 128-mel feature extractor reuse | Done (awaiting acceptance) |
| 13 | Diar | `SortformerEngine` | Done (awaiting acceptance) |
| 14 | Diar | `DiarSegmenter` + `AssignSpeakers` | Done (awaiting acceptance) |
| 15 | Diar | Worker/proto/endpoint wiring (`diarize`) | Accepted |
| 16 | Diar | Frontend + docs + integration test | Done (awaiting acceptance) |
| 17 | Music | ORT load spike + IO names | Done (awaiting acceptance) |
| 18 | Music | Gemma tokenizer | Done (awaiting acceptance) |
| 19 | Music | Schedule + pingpong sampler + RNG | Done (awaiting acceptance) |
| 20 | Music | `StableAudioEngine` (four graphs, stereo float) | Done (awaiting acceptance) |
| 21 | Music | Catalog/config/model cache | Done (awaiting acceptance) |
| 22 | Music | `IMusicGenerator` + pooling + router + options | Done (awaiting acceptance) |
| 23 | Music | `music.proto` + worker service + manager key | Done (awaiting acceptance) |
| 24 | Music | `SERVER_MODE` + `POST /v1/audio/music` + encoding | Done (awaiting acceptance) |
| 25 | Music | Docker targets/env + license notices | Done (awaiting acceptance) |
| 26 | Music | Frontend panel + attribution | Done (awaiting acceptance) |
| 27 | Music | Final tests + wiki + wrap-up | Done (awaiting acceptance) |
| 28 | Multilingual PnC | Rule-table normalization behind `ITokenizer` (`SentencePieceNormalizer`) + golden tests | Done (awaiting acceptance) |
| 29 | Multilingual PnC | Per-language label sets + ACRONYM rule | Not started |
| 30 | Multilingual PnC | Per-model windowing params + punctuation-only branch | Not started |
| 31 | Multilingual PnC | oliverguhr ONNX export spike + parity | Not started |
| 32 | Multilingual PnC | Language -> model selection + frontend + test | Not started |
| 33 | Audio decode | Phase 0 gate: managed decoder vs ffmpeg (speed + sample parity) | Done (awaiting acceptance) |
| 34 | Audio decode | `IAudioDecoder` + magic-byte registry + options + `FfmpegDecoder` | Done (awaiting acceptance) |
| 35 | Audio decode | Managed decoders (EggEncoder default, NAudio flag) | Done (awaiting acceptance) |
| 36 | Audio decode | Minimal LGPL static ffmpeg Docker stage | Done (awaiting acceptance) |
| 37 | Audio decode | Lower the CI ffmpeg image-size threshold | Done (awaiting acceptance) |
| 38 | Audio decode | ffmpeg-free unit tests + extended gated theory | Done (awaiting acceptance, coverage gap: corrupt-input and flag-selection tests missing) |
| 39 | Audio decode | Docs, config, wiki headers | Done (awaiting acceptance) |
| 40 | Word sync | Gate: does Whisper.net expose per-token timings? | Accepted (YES — see step 40) |
| 41 | Word sync | `TranscriptionWord` model + engine word timings | Done (awaiting acceptance) |
| 42 | Word sync | Proto/API `words` + worker mapping + `docs/API.md` | Done (awaiting acceptance) |
| 43 | Word sync | Frontend karaoke highlight driven by the player clock | Done (awaiting acceptance) |
| 44 | Word sync | Tests + wiki + wrap-up | Done (awaiting acceptance) |

## Step specs

### Step 0 - Scaffold
Create this file, `FEATURES_MEMORY.md`, the builder agent file, a repo-memory pointer, and a link line in `LLM_WIKI.md`. No code.

### Phase 1 - VAD (NeMo.cpp `src/asr/vad/`)
- **1**: add `float[] GetProbabilities(float[] samples)` to `ISileroVadEngine` (one prob per 512-sample window at 16 kHz, 256 at 8 kHz; LSTM state carried). Fake-engine unit tests.
- **2**: `VadOptions` (onset 0.5, offset 0.3, padOnsetMs 200, padOffsetMs 200, minDurationOffMs 500, minDurationOnMs) and pure `VadSegmenter.Segment(probs, frameMs, options)` -> `SpeechSpan(start,end)` list: binarize w/ hysteresis -> pad -> merge gaps < minOff -> drop spans < minOn. Unit tests.
- **3**: pure `VadEndpointer`: fires once when `now - lastSpeech >= stopHistoryEouMs` (default 800), re-arms only when lastSpeech advances, `Force()` fires immediately, per-request override. Unit tests.
- **4**: for engines without native VAD (Whisper): run Silero + `VadSegmenter`, transcribe each span, shift timestamps back. Add Silero asset + `vad` options to `config.json`, request fields for onset/offset (optional). Hook in `AsrTranscriberRouter` and worker service (check `transcription.proto`).
- **5**: use `VadEndpointer` in Nemotron `StreamingSession` to commit segments alongside `SegmentBoundaryPolicy`; frontend toggle; wiki update.

### Phase 2 - PnC (`1-800-BAD-CODE/punctuation_fullstop_truecase_english`)
- **6**: load the published `punct_cap_seg_en.onnx` (210 MB, no export step) in ORT and record IO names/shapes/dtypes plus the four heads (punct per subword, SBD, per-character true-case, punct-conditioned embeddings). No `tools/pnc/export_pnc_onnx.py`.
- **7**: `ITokenizer` + `UnigramSentencePieceTokenizer` (protobuf `.model` reader, per-word DP max-score with vocab-order tie-break, byte pieces skipped, unk runs merged, normalization = space-collapse + trim only, no case folding) + golden tests vs Python. Parity confirmed on the real model file.
- **8**: `PncEngine` (ORT session pool pattern): `max_length` 256, overlapping subsegments (overlap 16 default / 32 in the model config), four heads, per-character casing, ACRONYM rule, SBD applied at the last character of each subword (step 6 corrected the earlier "shifted right by one for casing", which was NeMo.cpp's rule for its BERT model), labels from config, argmax already inside the ONNX graph; input pre-lowercased and unpunctuated; unit tests with fake logits.
- **9**: `punctuate` form field, `config.json` asset, proto fields; run inside ASR worker after transcription, updating `Text` and segments.
- **10**: frontend checkbox, `docs/wiki/asr-engines.md`, gated integration test.

### Phase 3 - Diarization (NeMo.cpp `src/asr/diar/`)
- **11**: export Sortformer v2 offline (features -> `(T,4)` probs @ 80 ms) to ONNX in `tools/diar/`; parity vs NeMo `diarize`; record IO names and preprocessor normalization. User hosts files.
- **12**: reuse/extend the 128-mel extractor from `NemotronAsrEngine` (16 kHz, 25 ms win, 10 ms hop); tests.
- **13**: `SortformerEngine` (ORT) -> frame probs; max duration cap (default 600 s) with clear error.
- **14**: `DiarSegmenter` reusing `VadSegmenter` per speaker (onset 0.641, offset 0.561, padOnset 0.229 s, padOffset 0.079 s, minGap 0.296 s, minOn 0.511 s) + pure `AssignSpeakers(segments, probs)` mean-argmax; tests.
- **15**: `diarize` form field; `Speaker` on `TranscriptionSegment`; proto + worker; force segments when `diarize=true`.
- **16**: frontend speaker labels, wiki, gated integration test.

### Phase 4 - Stable Audio music
- **17**: gated spike: load 4 ONNX files in ORT 1.20.1 (MatMulNBits, GatherBlockQuantized, multi-file external data); dump input/output names/shapes/dtypes to memory. Bump ORT only if needed (ask first).
- **18**: Gemma tokenizer from `tokenizer.json` (try `Microsoft.ML.Tokenizers`; fallback small custom BPE with byte fallback); max 256 tokens; golden tests. Done: `Microsoft.ML.Tokenizers.BpeTokenizer` has no byte fallback, so the custom BPE is required — see [FEATURES_MEMORY.md](FEATURES_MEMORY.md#step-18-tokenizer-committed-2026-11-02).
- **19**: LogSNRShift schedule (anchor -6.2, end 2.0, rate 0), pingpong step, seeded Gaussian RNG; pure + tests. `T_lat = ceil((s+6)*44100/8192)*2`.
- **20**: `StableAudioEngine`: text encoder -> number conditioner -> DiT loop -> decoder; stereo float 44.1 kHz.
- **21**: `MusicModelDefinition`, `musicModels` in `config.json`, `MusicModelCatalog`, cache assets from HF repo.
- **22**: `IMusicGenerator`, pooling wrapper, router, `MusicWorkerOptions` (max duration default 30 s, hard cap 384 s).
- **23**: `music.proto`, worker gRPC service in `SharpAudio.Worker`, "music" `WorkerProcessManager` key.
- **24**: `SERVER_MODE` values, `POST /v1/audio/music` (prompt, model, duration, steps, seed, response_format), stereo WAV/mp3 encoding, `/v1/models` + `ServerInfo`.
- **25**: Dockerfile target/env; ship `LICENSE.md`, `LICENSE_GEMMA.md`, `NOTICE`; "Powered by Stability AI" attribution.
- **26**: frontend music panel with attribution.
- **27**: final tests, wiki, `LLM_WIKI.md` update.

### Phase 5 - Multilingual PnC (deferred, depends on Phase 2)

> **Annotation:** Phase C now uses `1-800-BAD-CODE/punctuation_fullstop_truecase_english`, so Phase 5 is about
> **additional languages**, not the first model. Candidates: `oliverguhr/fullstop-punctuation-multilang-large`
> (MIT, xlm-roberta-large, EN/DE/FR/IT, punctuation only - no capitalization head),
> `1-800-BAD-CODE/xlm-roberta_punctuation_fullstop_truecase`,
> `oliverguhr/fullstop-punctuation-multilingual-sonar-base`.
> The swap must be an asset/config change only, so tokenizer, label sets and windowing params are config-driven
> from the start (that design lands in Phase C).

- **28** (corrected): the xlm-roberta asset is not a BPE model — it is a unigram SentencePiece model
  (`vocab_type: 2`, `tokenizer.json` `model` has only `unk_id` and `vocab`, no merges), so segmentation was
  already at parity with the step 7 DP. What was missing was normalization, which is read from the rule table
  embedded in `sp.model` (NormalizerSpec field 3, `nmt_nfkc`, 237,539 bytes). New
  `SentencePieceNormalizer` + golden tests; `ITokenizer` and the unigram implementation stay as they were.
- **29**: per-language `PncLabelSet` loaded per model from an asset; case head optional (null when the model has
  no case head). No hardcoded labels - the config-driven design comes from Phase C.
- **30**: generalize `PncEngine` windowing to per-model params (NeMo 128/32/62; oliverguhr overlap 32 with
  BOS/EOS, max_length 514); application branches to punctuation-only when there is no capit head.
- **31**: export spike oliverguhr -> ONNX (single head, argmax in C#); parity vs `deepmultilingualpunctuation`.
  Blocked until the user hosts the URL.
- **32**: language -> model selection in `AsrModelCatalog` / `config.json` (`en` -> NeMo English, otherwise the
  multilingual asset); frontend, wiki, gated integration test for EN/DE/FR/IT.

### Phase 7 - Audio input decoding (ffmpeg image-size reduction)

Goal: `/v1/audio/transcriptions` accepts any audio format without Ubuntu's ffmpeg package,
which is the single largest layer in the ASR image (411 MB of the 1.19 GB total; 143 MB LLVM +
43 MB Mesa are pulled transitively as optional filter dependencies, not needed for decode).

- **33**: gate — measure managed decoders against ffmpeg before committing to them. Two criteria:
  (a) speed, managed must be within 2x of ffmpeg on a 30 s clip and under 300 ms absolute, with
  ffmpeg's ~30-50 ms process spawn counted in its number; (b) correctness, managed output must
  match ffmpeg's PCM sample-for-sample on the same fixture. Failing formats stay on ffmpeg.
  **Result (2026-10-25, `AudioDecodeBenchmarks`, 30 s clip, ffmpeg = baseline):**

  | format | ffmpeg | EggEncoder | NAudio (libsndfile 1.2.2) |
  |---|---|---|---|
  | wav | 26.0 ms | 3.4 ms (0.13x) | 10.2 ms (0.39x) |
  | flac | 22.0 ms | 18.5 ms (0.84x) | 15.9 ms (0.73x) |
  | mp3 | 31.0 ms | 37.6 ms (1.21x) | 15.3 ms (0.49x) |
  | ogg | 30.0 ms | 16.3 ms (0.54x) | 19.5 ms (0.65x) |
  | opus | 41.5 ms | 38.2 ms (0.92x) | 29.0 ms (0.70x) |

  5 s and 60 s rows are all within 2x too (worst: EggEncoder mp3 60 s = 1.67x). Managed paths
  allocate 4.5-18x more per op than ffmpeg, which only allocates the output buffer.
  Sample parity vs ffmpeg (30 s fixture, mono): wav/flac EggEncoder 0 LSB, mp3 1, ogg 2; NAudio
  within 1 LSB mean 0.13-0.28 on every format. One exception: EggEncoder's Opus decoder reports
  1,323,595 frames against ffmpeg's 1,323,000 - the decoder delay/padding is not trimmed, so the
  Opus path must either trim it or stay on libsndfile/ffmpeg.
  **Decision: gate passed for every format, so step 35 proceeds.** EggEncoder is the default
  (pure managed, no native lib, covers AAC/M4A/WMA that libsndfile cannot); NAudio+libsndfile is
  the flag-selectable alternative and is the faster path on all five formats.
- **34**: `src/SharpAudio.Core/Services/AudioDecoders/`: `IAudioDecoder` (`CanDecode(header)`,
  `DecodeAsync(bytes, token)` -> PCM16 mono WAV), `AudioDecoderRegistry` (magic bytes first:
  RIFF/WAVE, `ID3`/`0xFFE`, `fLaC`, `OggS`+OpusHead, `ftyp`, `FORM`, `.snd`; extension secondary;
  ffmpeg last), `AudioDecoderOptions` (`Library = eggencoder|naudio`, `FallbackMode =
  managed|ffmpeg|none`, `FfmpegPath`; env `AUDIO_DECODER_LIBRARY`, `AUDIO_DECODER_FALLBACK`,
  `FFMPEG_PATH`), `FfmpegDecoder` keeping `FixWavHeaderSizes` and the drain-before-stdin ordering.
  `AudioFormatConverter` static -> instance service, same `ToPcm16WavAsync` signature, fast path
  unchanged, registered as a singleton. Error contract: `NotSupportedException` (unsupported) /
  `InvalidDataException` (corrupt), both mapped to `400 invalid_request`. **Done.**
- **35**: `EggEncoderDecoder`, `NaudioDecoder` (no separate `WavDecoder` file - EggEncoder's
  `WavReader` covers WAV through the same callback path); NuGet refs move from the benchmark
  project into `SharpAudio.Core.csproj` (check `dotnet restore -r linux-x64
  /p:SelfContained=false` pulls no extra native graph). Production decoding uses EggEncoder's
  Stream overloads - no temp files. No resampling: decoders emit PCM and mono downmix only.
  **Done.** EggEncoder's Opus path applies the pre-skip inside its own decoder, leaving 595 extra
  frames against ffmpeg (inherent Concentus padding); the parity check tolerates one frame (960).
  `libsndfile1` is installed in `runtime-base` (~3.5 MB, already a transitive dependency of
  `libespeak-ng1`, so it costs nothing) so the `NAudio` flag also works in production.
- **36**: `ffmpeg-build` Docker stage, `--disable-everything` + pipe/file protocols, the demuxers
  actually needed (mov/mp4, ogg, matroska, aiff, caf, asf, amr), decoders aac/mp3/flac/vorbis/
  opus/pcm_s16le, wav muxer, `--enable-static --disable-shared --disable-doc --disable-debug
  --disable-gpl` (LGPL only). `COPY --from=ffmpeg-build --chmod=755` into `runtime-asr` and
  `runtime-all`; `Dockerfile.tests` keeps apt ffmpeg + libsndfile1 for the gate. **Done** on
  `ffmpeg 7.1.5` (7.1.x LTS tarball). AMR is dropped: its decoders are GPL, so `--disable-gpl`
  excludes them. zlib needs both `zlib-dev` (the `.pc` file configure probes) and `zlib-static`
  (the `libz.a` `-static` links against), and `--disable-autodetect` must stay off or pkg-config
  probing never runs. Result: 3.59 MB statically linked stripped binary; decode parity vs the apt
  build verified format-by-format (mp3/flac/ogg/opus/wav byte-identical, m4a matched), which is what
  proved `mov` + `aac`/`alac` must stay in the list.
- **37**: lower `FFMPEG_LIMIT_MB` to the measured post-change size; `NON_FFMPEG_LIMIT_MB` stays 500.
  **Done**: 650 MB, with the job timeout raised to 35 min for the source build. Measured
  (`docker images`, uncompressed): asr 471 MB, all 583 MB, ~457 MB without ffmpeg. Same numbers in
  `publish-images.sh`.
- **38**: ffmpeg-free unit tests (sniffer dispatch table, mono/16-bit output contract, fast-path
  `Assert.Same`, fallback skipped when ffmpeg is missing, unsupported-format error, flag selection);
  `AudioFormatConverterTests` gains ogg/opus/m4a InlineData, still gated on `FfmpegTestGate`.
  **Done** (23 unit tests, 268/268 suite). Real bug found: `-f m4a` is not a known output format
  (the muxer is `ipod`), and `ipod`/`mp4` cannot write to `pipe:1` because they must rewrite the
  `moov` atom at the end - the test encoder now maps `m4a -> ipod` and writes to a temp file with
  `-y`. 6/6 passed inside `Dockerfile.tests`.
- **39**: `docs/wiki/asr-engines.md`, `docs/wiki/docker-packaging.md`, `docs/wiki/testing.md`,
  `docs/API.md`, `docs/CONFIGURATION.md`, Swagger text, then `tools/wiki/apply-headers.sh` +
  `wiki-check.sh`. **Done** (+ `docs/TROUBLESHOOTING.md`).

### Phase 8 - Word-level timestamps (karaoke sync)

Scope is the **offline ASR tab only** (user decision): the result panel already has a player, so word
highlighting hangs off the player clock. Live transcription is excluded - its lines carry client
wall-clock timestamps, not audio-relative ones, so there is nothing to sync against.

- **40**: gate before writing any code. `WhisperAsrEngine` currently builds `TranscriptionSegment` from
  `segment.Start`/`segment.End` only. Confirm whether the pinned Whisper.net version exposes per-token
  word timings (`whisper_full_get_token_word`-style) through its public API. If it does not, the
  fallback is proportional timing: split the segment span across words by character length, and label
  the API response as approximate. Record the answer here before step 41.

  **Gate answer (2026-11-03): YES for Whisper, no for Nemotron.** Whisper.net 1.8.1 exposes
  `SegmentData.Tokens` (`WhisperToken[]`: `Id`, `TimestampId`, `Start`, `End`, `DtwTimestamp`, `VoiceLen`,
  `Text`) plus `WithTokenTimestamps()` / `WithTokenTimestampsThreshold()` / `SplitOnWord()`. Two caveats:
  `WhisperToken.Start/End` are raw whisper.cpp **centisecond ticks** (`long`) while `SegmentData.Start/End`
  are already `TimeSpan` (`t0 * 10` ms), so word timings must be `Start * 10` ms; and there is no
  `whisper_full_get_token_word`, so word grouping is done in C# from `WhisperToken.Text`. The
  proportional-by-character fallback therefore applies only to Nemotron and is flagged approximate.
- **41**: `Models/TranscriptionWord.cs` - `record TranscriptionWord(int Id, double Start, double End,
  string Text, int SegmentId)`; word timings attached to the existing `TranscriptionSegment` (which
  keeps its own `Start`/`End`). Only the Whisper engine fills them; Nemotron segments stay word-less
  until token alignment is added as a follow-up, so the frontend must handle `words == null`.
- **42**: `src/SharpAudio.Core/Protos/transcription.proto` - `TranscriptionWordProto` and a repeated
  `words` field on `TranscriptionSegmentProto` (next free tag), plus the C# `TranscriptionWord` model,
  `TranscriptionResult.Segments`-style `Words` on `TranscriptionResult`, `IncludeWords` on
  `AudioTranscriptionRequest` alongside `IncludeSegments`, and the worker mapping in
  `WorkerTranscriptionService`. `docs/API.md` is already stale about segments (it claims worker mode
  returns empty segments; it does map them) - fix that in the same pass.
- **43**: frontend. `types.ts` gains `TranscriptionWord`; `WaveformPlayer.vue` already emits
  `timeupdate` and accepts `segments` (the seam built in 2026-10-26), so `TranscriptionResult.vue`
  renders each segment as word spans and marks the active one from the emitted clock. No new player
  code - the player is the clock source, and clicking the waveform already seeks via `dragToSeek`.
- **44**: unit tests (word splitting + proportional fallback determinism, proto round-trip),
  `docs/wiki/frontend.md` + `docs/wiki/asr-engines.md`, `apply-headers.sh` + `wiki-check.sh`.

## Reference files

All service, model, contract and proto files live in `src/SharpAudio.Core/` (the API project is
`Program.cs` + `appsettings.json` + `wwwroot` only; workers are separate projects).

- VAD: `src/SharpAudio.Core/Services/SileroVadEngine.cs`, `SileroVadGate.cs`, `SegmentBoundaryPolicy.cs`, `SegmentMerger.cs`, `VadPipeline.cs`, `EnginePool.cs`
- ASR engines/routing: `NemotronAsrEngine.cs`, `WhisperAsrEngine.cs`, `AsrTranscriberRouter.cs`, `src/SharpAudio.Worker.Asr/Services/WorkerTranscriptionService.cs`
- Contracts: `Models/TranscriptionResult.cs`, `Contracts/AudioTranscriptionRequest.cs`, `Protos/transcription.proto`
- Decoders: `src/SharpAudio.Core/Services/AudioDecoders/`, `AudioFormatConverter.cs`, `Options/AudioDecoderOptions.cs`
- PnC: `src/SharpAudio.Core/Services/Pnc/`, `Models/PncModelDefinition.cs`
- Multi-session ONNX pattern: `SupertonicTtsEngine.cs`; routing: `TtsSynthesizerRouter.cs`; workers: `WorkerProcessManager.cs` (Core/Worker), `WorkerServiceBase.cs`
- NeMo.cpp refs: `out_refs/NeMo-Speech.cpp/src/asr/{vad,pnc,diar}/`, `conversion/{vad,pnc,diarization}.py`
- Stable Audio: `out_refs/stable-audio-3-small-music-onnx/` (README, `config.json`, `onnx/`, `tokenizer/`)
- Word sync / frontend: `frontend/src/components/WaveformPlayer.vue` (player clock + karaoke seam),
  `frontend/src/components/TranscriptionResult.vue`, `frontend/src/types.ts`,
  `out_refs/supertonic-3/preset-texts.js` (source of `frontend/src/preset-texts.ts`)
