# Features Memory (agent handoff log)

> Update at the end of every step. Keep it short and factual. Source of truth for step status is
> [FEATURES_PLAN.md](FEATURES_PLAN.md).

## Current state

- Music is the priority phase (user decision). Last completed music steps: **27** (final tests + wiki +
  `LLM_WIKI.md` wrap-up), **26** (frontend music panel + attribution + `GET /api/music-models`), **25**
  (license texts shipped in the image + MP3 encoder gate), **24** (`MusicResponseEncoder` +
  `POST /v1/audio/music` + music merge in `/v1/models`), **23** (`MusicWorkerHandler` in
  Core + thin worker service, report-only health-check seam, `configureOptions` hook), **22** (`IMusicGenerator`,
  `IMusicEnginePool`, `MusicGeneratorRouter`, `MusicWorkerOptions` resolvers + `MaxSteps`, stereo WAV writer,
  in-process DI wiring), **21** (`MusicModelCatalog`, `musicModels` in `config.json`, license notice in startup
  output and `docs/MODELS.md`), **20** (`StableAudioEngine`, four graphs, stereo float 44.1 kHz) and **19**
  (schedule + pingpong sampler + committed golden gate tests) — all awaiting acceptance. Step 19's committed values were superseded by the
  schedule decision below and recaptured. RNG is landed as an injectable `LatentNoiseSource`: the golden tests
  feed an integer-formula ramp because numpy's PCG64 is not reproducible in C#, and `SeededGaussian` is the
  production source, tested for determinism only.
- Last completed step outside music: **10** (PnC frontend checkbox, gated engine golden test, wiki pass) —
  awaiting acceptance. Two real bugs fixed on the way: single-index reads on 2-D label tensors, and padding
  the batch to `MaxLength` (see Gotchas).
- Steps 11 and 12 (diar export gate, shared mel frontend) are awaiting acceptance; **step 13**
  (`SortformerEngine` + config reader + ORT seam + 400 s cap), **step 14** (`DiarSegmenter` +
  `AssignSpeakers`, per-speaker `VadSegmenter` reuse, end clamp for NeMo parity, mean-argmax) and
  **step 15** (`diarize` form field, `Speaker` on `TranscriptionSegment`, worker handler + catalog + pool,
  `DiarizingTranscriber` decorator, endpoint wiring) is **approved** (2026-11-06), and **step 16**
  (frontend speaker labels, wiki, gated integration test) is done and awaiting acceptance. Step 11
  gate answered YES (2026-11-04) and the user chose to export locally and keep ONNX artifacts in
  `model-cache/` (untracked), so only the export tool and the golden constants are committed.
- Re-review pass (2026-10-26, the 17 drift items): docs/wiki/plan/memory now agree with code. One real
  bug found and fixed — `WorkerProcess` liveness on a released handle (see Gotchas). Remaining drift is
  informational: `IAudioDecoder`/`AudioDecoderOptions` are registered unconditionally while
  `AudioFormatConverter` is registered only under `mode.Asr`; `IPncEnginePool` is consumed in-process
  only; `FfmpegGate` in the benchmarks is an intentional documented copy of `FfmpegTestGate`.
  Verification: build clean, wiki check 229 mapped files, unit 274/274, frontend typecheck + build.
  Two findings, both now closed: `.dockerignore` `**/*.md` excluded the ASR corpus fixture (fixed with a
  negation), and EggEncoder rejected ffmpeg-produced 16 kHz m4a (see Gotchas) — fixed by the sample-rate
  gate, so the integration suite is **Passed 29 / Failed 0 / Skipped 18** and the m4a case now falls back
  to ffmpeg as intended.
- Step 10 left the plan tracker stale in the other direction: rows 34-39 say "Not started" while their
  step specs say Done; row 10 now says Done (awaiting acceptance).
- Previously: step **33** (Phase 7 audio-decode gate: `AudioDecodeBenchmarks` + sample-parity
  verifier, run inside `Dockerfile.tests`). Both criteria passed on all five formats, so step 35
  (managed decoders in `SharpAudio.Core`) was in scope; numbers in [FEATURES_PLAN.md](FEATURES_PLAN.md#phase-7---audio-input-decoding-ffmpeg-image-size-reduction).
  User decisions locked for this phase: LGPL-only ffmpeg build, source build of a minimal ffmpeg,
  both decoder libraries behind a runtime flag with **EggEncoder as default** and NAudio as the
  flag-selectable alternative, benchmark gate first.
- Previously: step **9** (PnC wiring: catalog, engine pool, applier, decorator,
  `punctuate` form field, proto fields 25-27, worker application), accepted by the user on
  2026-10-25; the user asked to stop there.
  Step 8 was accepted by the user on 2026-10-25 (with the verified collector rule); steps
  0, 6, 7 accepted; 17, 1, 2, 3, 4, 5 accepted or awaiting acceptance.
- Phase C model decision (user): **`1-800-BAD-CODE/punctuation_fullstop_truecase_english`** - already ONNX
  on HF, so the export spike is gone and step 6 is just recording IO names. WordPiece is dropped; the
  tokenizer is unigram SentencePiece behind `ITokenizer` (user chose "ITokenizer + SentencePiece/unigram
  first"), so the multilingual phase is now additional languages only.
- Step 10 (2026-10-26, awaiting acceptance): frontend `punctuate` checkbox + payload field,
  `docs/wiki/asr-engines.md` PnC section, gated engine golden test. User stopped after step 9 and gave
  permission for step 10 with three decisions: change the code default of `AudioDecoderOptions.FallbackMode`
  to **Managed** (the wiki env table already says Managed; the code still says `Ffmpeg` and is not yet
  changed), keep `amr` documented as **ffmpeg-only**, and start with step 10.
- Test counts (2026-11-03, step 28): **345 unit test cases** (345 pass), **65 integration cases**
  (32 pass / 33 skip with the multilingual asset mounted, 29 pass / 36 skip without it). Wiki check covers
  **261** mapped files. The old 119 / 106 / 160 split no longer holds
  (`WikiHeaderCoverageTests` is one theory inside the unit project, not a separate suite).
- Step 38's log row overstates its coverage: the sniffer dispatch table, registry preference/fallback-mode
  and converter tests exist, but there is **no** corrupt-input `InvalidDataException` test, no NAudio
  output-contract test, and no `Library` flag-selection test (that logic lives in `Program.cs`), and
  `config.json` has no `AudioDecoderOptions` sample section.
- Step 7 revision (user-requested, 2026-10-25): pieces grouped per word, special pieces can never match
  input text, `MaxPieceLength` excludes specials, byte-fallback support, performance work, normalization
  ownership decided (tokenizer stays parity-only; the engine pre-lowercases and strips punctuation in
  step 8). 119 unit tests, gated golden test 2/2 (13 cases + word grouping), python reference 34/34.
- Spike script: `tools/music/spike_ort_load.py` (+ `tools/music/requirements.txt`).

### Step 11 Sortformer export gate (2026-11-04, awaiting acceptance)

- Gate answered YES in the spike container. `tools/diar/export_sortformer.py` restores the checkpoint
  (`model-cache/diar-checkpoint/sortformer_v2.nemo`, whose embedded `model_config.yaml` is what installed
  NeMo 3.0.0 accepts — the checkout YAML has extra `sortformer_modules` keys), sets `streaming_mode = False`,
  and exports an `nn.Module` wrapper around `frontend_encoder` + `forward_infer`.
- Export IO names: inputs `features` `(1, 128, frames)` (mel, frame axis dynamic) and `features_length`;
  single output `probs` `(1, frames/8, 4)` — the 8x subsampling conv is inside the graph, so the output is
  already 80 ms frames. Opset 17.
- `concat_and_pad` is untraceable (Python loop with dynamic slicing), so the offline graph must not call it;
  zero-length spkcache/fifo is what `forward_for_export` needs for parity, and the wrapper avoids it.
- Preprocessor contract (from the checkpoint config + installed NeMo): `normalize: "NA"` (no per-feature
  z-score), 16 kHz, 25 ms window, 10 ms hop, n_fft 512, 128 mels, Slaney mel norm, fmin 0 / fmax sr/2,
  preemphasis 0.97, `log_zero_guard` add-type `2^-24`, symmetric Hann (`periodic=False`), `dither 1e-5`
  applied only when `training` — so `model.eval()` matters, and `torch.onnx.export` flips the module to
  training mode (re-enter `eval()` before any post-export torch comparison).
- Offline path requires peak normalization `x * 1/(max(x) + 1e-3)` applied once; the streaming path does not
  apply it. Applying it twice produced a 0.40 parity error earlier.
- Golden fixture `out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav` (60 s, 16 kHz mono): 750
  frames, mean per speaker `[0.2653, 0.2573, 0.1084, 0.0007]`; ORT vs torch max abs diff 7.2e-7 at the traced
  length and 7.5e-7 at a different frame count (dynamic axis confirmed at 300 and 563 frames).
- Segmentation parity (`tools/diar/probe_parity.py`, `tools/diar/probe_order.py`): pure hysteresis + pad +
  gap merge + min-duration filter reproduces NeMo `diarize` on the fixture for all four speakers. Two notes:
  NeMo's `filtering` applies `min_duration_on` **before** the short-gap merge (VadSegmenter merges then
  filters) — on this fixture the order makes no difference, but it can on other audio; and NeMo's final
  segment end is `len(p) * frame` only when the last frame is above the offset, so a trailing segment can
  differ by one frame (60.07 vs 60.08 here). NeMo `diarize` defaults to `streaming_mode = True`, so parity
  must force `streaming_mode = False` to match the exported graph.
- Discrepancy for step 13: plan says max duration cap default 600 s, but `pos_emb_max_len` 5000 x 8 x 10 ms
  = 400 s (6.6 min) is the hard graph limit (NeMo.cpp throws there). **User decision (2026-11-04): the cap is
  400 s**, the graph limit, with a clear error.
- **User decisions locked for Phase B (2026-11-04)**: permission to start step 12; cap = 400 s; keep
  `VadSegmenter`'s ordering (short-gap merge then `min_duration_on`) and document NeMo's
  `filter_speech_first = 1.0` difference as a note; diarization stays worker-only (no in-process
  `IDiarizer`) because `SingleActiveEnginePool` holds one engine per worker; `TranscriptionSegment` is
  extended as a record (breaking); shared `MelFrontendOptions` + `MelSpectrogramExtractor` with Nemotron
  calling it with `normalize="NA"` + periodic Hann so its parity tests are unaffected; 80 ms frame
  aggregation stays inside the ONNX graph so `DiarSegmenter` works at a single `frameMs = 80`.

### Step 12 shared mel frontend (2026-11-04, awaiting acceptance)

- `Options/MelFrontendOptions.cs` + `Services/MelSpectrogramExtractor.cs`: the shared 128-mel log-mel frontend
  (Slaney triangular filterbank with area normalization, radix-2 FFT, Hann window, preemphasis 0.97,
  `log_zero_guard` add-type `2^-24`). Both conventions place the window **centred inside the FFT frame** at
  offset `(nFft - winLength) / 2 = 56` (settled by brute-force offset search against `torch.stft` ground truth;
  `fe.h`'s `stft_center_window = false` is a legacy default that `diar_pipeline.cpp` overrides to true). They
  differ only in frame alignment: Sortformer centres frames (`n_fft/2` pad both sides), Nemotron left-aligns
  frames with trailing pad and carries the previous chunk's raw non-emphasized tail as left context.
- `FrameCount` is `samples / hop_length` (NeMo's `get_seq_len` reduces to this: 6000 frames for the 60 s
  fixture). `Process` is stateful across calls via `Reset()`. `normalize: "NA"` means normalization is skipped;
  `dither 1e-5` applies only when `training`, so eval mel is deterministic.
- Golden reference `tools/diar/mel_reference.py` mirrors C# dtype and rounding point-for-point, so
  SHA256 checksums are exact, not approximate. Constants: filterbank `254971941fad02cc`, ramp(6400)
  `789eee94931bfd43` for **both** conventions after `Reset()` (the centred-window correction superseded the
  earlier Sortformer value `61461acc41370bd2`), Nemotron streamed `Ramp(3200)` + `Ramp(3200, 65537)`
  `01d4a36f18d0242a`. Librosa comparison max abs diff `3.725290298461914e-09` (float32 rounding only, 102 rows)
  — the formula is identical. NeMo computes in float32 tensors whereas the reference and C# accumulate in
  double, so log-mel parity is ~1.5e-4 — accepted, and the graph goldens are asserted with tolerance.
- **Signed zero gotcha**: the filterbank checksums differed while every cell matched, because numpy's
  `np.maximum(0, ...)` can return `-0.0` where C# `Math.Max(0, ...)` returns `+0.0`. The reference canonicalises
  with `+ 0.0`. A SHA256 golden must mirror dtype and rounding exactly, or be asserted with tolerance.
- A symmetric Hann window is zero at both ends (`0.5 - 0.5*cos(0)`), so a golden test must not assert
  `Window[1] != 0`; assert a mid-window index instead.
- `NemotronFeatureExtractor` is now a caller of the frontend (it keeps only the mel frame cache); its own DSP
  was deleted, and no existing test asserts mel values, so Nemotron parity is unaffected.
- Test count: **359 unit tests (359 pass)**; wiki check 270 mapped files, passes. New `## Mel frontend` section
  in `docs/wiki/asr-engines.md`, `MelFrontendGoldenTests.cs` added to `docs/wiki/testing.md`.
- Gotcha: `./tests/run-tests.sh build` runs the compose `build` service, not the `unit-tests` image — new test
  files need `docker compose -f docker-compose.test.yml build unit-tests` before `./tests/run-tests.sh unit`.

### Step 13 Sortformer engine (2026-11-05, awaiting acceptance)

- `Services/Diar/SortformerEngine.cs` (frontend + peak normalization + cap) and
  `Services/Diar/OnnxSortformerPredictor.cs` (the ORT seam, `ISortformerPredictor` so unit tests can use a fake
  graph). `SortformerModelConfig` + `SortformerConfigReader` read the checkpoint's embedded
  `model_config.yaml` without a YAML dependency, only from the blocks that own each key (`preprocessor`,
  `encoder`, `sortformer_modules`) — `train_ds` duplicates `window_stride`/`subsampling_factor` with different
  values, so block ownership matters. `preemph` is absent from the checkpoint config, so the reader defaults it
  to NeMo's 0.97.
- Cap decision applied: `DiarWorkerOptions.MaxDurationSeconds` = **400** (the graph's own `pos_emb_max_len`
  limit, 5000 x 8 x 10 ms), not the plan's 600. `Probs` throws a clear `InvalidOperationException` naming the
  frame count, the limit and the seconds. ORT happily runs 5001 frames, so the cap must be enforced in C#.
- Peak normalization matches NeMo's offline path bit-for-bit: `scale = 1f / (max + 1e-3f)` computed in float32
  (`np.float32(1.0) / (np.float32(max) + np.float32(1e-3))` in the reference), applied once.
- `IntraOpNumThreads = 1` is pinned (same as `StableAudioEngine`): a thread sweep on the fixture gave
  `d941ce4fe2400257` at 1 and 2 threads, `2169f3d84319fa60` at 4, `5979fb1d6f8ebcdb` at 8/16 — the container's
  `cpus: "12"` is a quota, not a thread cap, so ORT still spawns 16 intra-op threads. In Python the pin must be
  set on `SessionOptions` **before** creating the session (`InferenceSession` has no
  `set_intra_op_num_threads`).
- Mel golden recaptured for the centred window: ramp(6400) `789eee94931bfd43` (Sortformer == Nemotron for a
  single `Process` call after `Reset()`). Fixture: raw samples `96858fdcf0c8854f` (960000), raw centred mel
  `3d38dcb01e34c13c`, peak mel `78d2ab872f5ce69a` (6000 x 128) with peak scale `15.10207462310791`, probs
  `d941ce4fe2400257` at threads=1, shape (1,750,4), per-speaker means `0.265323, 0.257255, 0.108369, 0.000717`
  (maxdiff 8.94e-7 vs the torch golden). Two smaller goldens: peak ramp(3200) samples `7e87d04dbb6a403c`
  (scale `2.01200795173645`), its mel `ffffb4f51b06cc09` (20 x 128) → **2** output frames (not 5 — 3200/160=20,
  20/8=2); transposed 64x128 graph golden `383fc26fbf6e8edd` (1,8,4), means `0.207212672, 0.000944268,
  0.000000481, 0.000000037` — the earlier `b668d247e0e43642` was computed on an untransposed layout and is wrong.
- Mel parity must be a pure-arithmetic golden **unit** test (the unit image mounts only `test-results`), and
  graph parity can only be a **gated integration** test (`DiarModelGate` on `DIAR_MODEL_DIR` +
  `DIAR_TEST_WAV`, added to the `integration-tests` service as `${VAR:-}`; gate values must be container
  mount paths, e.g. `/cache/diar-checkpoint` and `/refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav`).
- Per-speaker means must be compared against rounded values (tolerance 6): float summation order moves the last
  digit (0.265322834 vs 0.265322).
- Test counts: **367 unit tests (367 pass)**, integration **67** — gate off 29 pass / 38 skip, gate on
  **31 pass / 36 skip** (both new Sortformer tests pass). Wiki check 278 mapped files, passes. Frontend
  typecheck + build pass, build clean.
- Wiki: new `## Model config` and `## Sortformer engine` sections in `docs/wiki/diarization.md` (with
  `sections:` entries for the four new files), `sortformer-golden-tests` + heading in `docs/wiki/testing.md`,
  `asr-engines.md` Sortformer framing corrected to the centred window, `docs/CONFIGURATION.md` row shows 400 s.
- Nothing committed yet for step 13. Housekeeping still open: `tools/diar/` has 23 throwaway `probe_*.py`
  files committed in `308b39f` (27 tracked total), which conflicts with the "only the export tool + golden
  constants get committed" decision — the user has not answered whether to drop them (`tools/pnc/` holds ~70
  spike/probe files, so it may be repo convention).

### Step 14 DiarSegmenter + AssignSpeakers (2026-11-05, awaiting acceptance)

- `Options/DiarSegmentationOptions.cs` (onset 0.641, offset 0.561, padOnset 229 ms, padOffset 79 ms,
  minDurationOff 296 ms, minDurationOn 511 ms) + `Services/Diar/DiarSegmenter.cs`. The segmenter runs each
  speaker column through the existing `VadSegmenter` with `options.ToVadOptions()`; `ToVadOptions()` exists
  because `VadOptions.WithOverrides` only copies onset/offset, so the other four fields need a full build.
- **Design decision**: `VadSegmenter` does not clamp a padded end to the audio duration (correct for ASR),
  but NeMo's `diar_segments_from_probs` clamps to `total`, which also makes a span active at the end finish
  at `total` rather than `total + padOffset`. `DiarSegmenter` applies `Math.Min(span.End, totalSeconds)` on
  top of the shared segmenter for NeMo parity, and `VadSegmenter` is left unchanged for ASR.
- Ordering note: `VadSegmenter` is binarize -> pad -> merge gaps < minOff -> drop < minOn (pyannote order).
  NeMo's postproc config sets `filter_speech_first = 1.0`, i.e. minOn before merge. Agrees on the fixture;
  documented as a divergence rather than patched.
- `AssignSpeakers` re-derives the speaker as the argmax of the double mean over the covered frames, first
  speaker wins ties, -1 when no frames. It is **not** a no-op on the segmenter's own output: on the fixture
  segment 9 (33.691-34.319, built from speaker 2's column) and segment 22 (59.451-60.0, speaker 2) are
  reassigned to speaker 1 because speaker 1 dominates the mean over the padded span. The first draft of the
  golden test asserted no-op and failed at position 9 — that assertion was wrong, not the code.
- Golden values (exact C# millisecond arithmetic, SHA256 first 16 hex over newline-joined rows): 23 segments,
  triples `caf8708ec9a20a9f`, speakers `922e7d14c9de95cd`. First segment 0.651/2.079/0; last two
  57.371/60.0/1 and 59.451/60.0/2 (clamped). Unclamped variant would be `ac10c10cc66ffdf5` (differs only in
  those two ends, 60.079 vs 60.0). Per-speaker raw spans before merge/filter: spk0 5, spk1 10, spk2 12, spk3 0;
  frames above onset 191/191/69/0; per-speaker max prob 0.9971/0.9898/0.9909/0.0194.
- Checksum format gotcha: the golden test must format with `F9` + `CultureInfo.InvariantCulture` to be
  byte-identical to the Python reference (`%.9f`); C#'s `R` format does not match.
- Test counts: **378 unit tests (378 pass)** — 11 new `DiarSegmenterTests`. Integration **69**: gate off
  29 pass / 40 skip, gate on **33 pass / 36 skip** (both new golden tests pass). Wiki check **282 mapped
  files**, passes. Build clean.
- Wiki: `## Segmentation` section in `docs/wiki/diarization.md` (thresholds, pyannote order, the clamp
  difference, mean-argmax), `DiarSegmenterTests.cs` added to `testing.md#unit-tests` and
  `DiarSegmenterGoldenTests.cs` to `testing.md#sortformer-golden-tests`, intro line updated.
- Nothing committed yet for steps 13 or 14.

### Step 15 diarize wiring (2026-11-05, awaiting acceptance)

- Five new Core files, all owned by `diarization.md`: `DiarModelCatalog` (`diarModels` section + built-in
  default `diar-checkpoint`, empty name resolves to the default), `DiarEnginePool` (shared `EnginePool`
  keyed `engine:name`, takes the graph file path because that is what the proxy sends), `DiarWorkerHandler`
  (resolve model, record active key, cap speakers, read wav, duration check, engine, segment, map to proto
  in start order), `SpeakerMapper` (largest overlap wins, summed per speaker, ties to the lower id, -1 for
  no overlap), `DiarizingTranscriber` (decorator over `IAsrTranscriber`; skips when `diarize` is off,
  streaming passes through).
- **Decisions locked before code**: `SpeakerMapper` is overlap-based, not frame-mean based — that is a
  different rule from `AssignSpeakers` and the wiki says so. -1 means "diarized but outside every turn",
  0 means "not requested". No `diarize` fields on `transcription.proto`: the ASR worker process cannot call
  the diar worker, so assignment happens API-side in the decorator. `transcription.proto` already had
  `speaker = 5`, and `WordTimingMapping`/`AsrWorkerProxyTranscriber` already round-trip it.
- DI: the inner transcriber is registered **as itself** and the interface is aliased to the decorator, so
  the decorator factory does not resolve itself. Idle tracking reaches only the inner transcriber (the
  Sortformer engine lives in the worker process and is tracked by the worker's own idle monitor).
- Endpoint: `form["diarize"]` / `form["diar_model"]`, `includeSegments = verbose_json || diarize`, 400
  `invalid_request` "Diarization is not enabled on this server." when `diarize` and `!mode.Diar`; `speaker` added to the
  verbose_json segment object between `text` and `words`.
- Worker `Program.cs` now mirrors the music worker (`configureServices` + `configureOptions` binding
  `DiarWorkerOptions`); `WorkerDiarService` is thin dispatch and must return `Task.FromResult` because the
  generated gRPC base returns `Task<DiarizeResponse>`.
- `config.json` has **no** `diarModels` section — the catalog's built-in default matches
  `model-cache/diar-checkpoint/`. HF URLs are needed only if a second checkpoint is hosted, so nothing to
  ask the user for.
- Test counts: **405 unit tests (405 pass)** — 27 new across `SpeakerMapperTests` (7),
  `DiarWorkerHandlerTests` (8), `DiarizingTranscriberTests` (7), `DiarModelCatalogTests` (5). Integration
  unchanged (69: 29/40 gate off, 33/36 gate on). Wiki check **291 mapped files**, passes. Build clean
  (0 errors, 11 pre-existing warnings).
- Wiki: new `diarization.md` sections `model-catalog`, `engine-pool`, `worker-handler`, `speaker-mapping`,
  `request-wiring`; four test files added to `testing.md#unit-tests`; `asr-engines.md` got the `diarize` /
  `diar_model` rows and the stale "no Speaker field yet" claim corrected. `docs/API.md` (form fields +
  `speaker` in the segment shape), `docs/CONFIGURATION.md` (`diarModels` field table) and `docs/MODELS.md`
  (diarization model section) updated.
- Three test-expectation mistakes caught by running them, not by reasoning: a 0.6-1.0 segment inside turns
  (spk0 0-1.0, spk1 0.8-3.0) overlaps 0.4 s with spk0 and 0.2 s with spk1 so spk0 wins; a segment entirely
  inside one turn takes that turn's speaker; the fake catalog must resolve by name because the handler
  resolves `request.ModelName`.
- Nothing committed yet for steps 13, 14 or 15.

### Step 16 frontend labels + wiki + gated integration test (2026-11-06, awaiting acceptance)

- **Decisions locked before code**: badge in the segment row only (no waveform overlay change); short
  `S0` badge + fixed palette, deterministic colour per speaker id rather than hashing; a `diarize`
  checkbox in `App.vue`'s ASR panel shown only when `serverInfo.diarEnabled`, no `diar_model` selector
  and no new endpoint; the integration test runs the full pipeline on the fixture (engine ->
  `DiarSegmenter` -> `SpeakerMapper`) against the committed step-14 goldens, not an HTTP round trip.
- `frontend/src/components/TranscriptionResult.vue`: `speakerLabel`/`speakerColor` + `.segment-speaker`
  badge, six-entry palette indexed by `speaker % length` so a speaker keeps one colour across the whole
  transcript, no badge for `undefined` or `-1` (nothing to label), border coloured by `currentColor`.
- `frontend/src/App.vue`: `asrForm.diarize`, "Identify speakers" checkbox gated on
  `serverInfo.diarEnabled`, `diarize=true` on the form, and `verbose_json` requested when either
  timestamps or diarize is on — diarize implies segments server-side, so labels arrive without the
  timestamps checkbox.
- New `tests/SharpAudio.Api.IntegrationTests/DiarizationPipelineGoldenTests.cs` (3 `SkippableFact`s,
  gated by `Support/DiarModelGate.cs`): handler through the real catalog and pool (segment checksum
  `caf8708ec9a20a9f`, pool key `sortformer:diar-checkpoint`), identity mapping reproducing the
  mean-argmax golden (`922e7d14c9de95cd`), and a seven-span transcript where the dominant speaker wins
  and one span in a gap between turns keeps `-1` (`687c077ea6f1183b`, speakers
  `[0, 0, 0, -1, 1, 1, 2]`).
- Wiki: `frontend.md` gained `### Speaker labels` and the components-table note; `testing.md` gained the
  `diarization-pipeline-golden-test` section; `asr-engines.md` no longer says the labels are missing;
  `diarization.md` no longer calls the frontend a later phase. All four dates bumped to 2026-11-06.
- Verification: build clean (0 errors, 13 warnings — the two extra xUnit1031s are pre-existing in
  `VadSpanTranscriberTests`, none from the new file), unit 405/405, integration 29 pass / 43 skip gate
  off and 36/36 gate on, frontend typecheck + build passed, wiki check 292 mapped files.

### Frontend (2026-10-26, user-requested, not a plan step)

- `frontend/src/components/WaveformPlayer.vue` is now the single player for both tabs (TTS + ASR), built
  on `wavesurfer.js ^7.12.9` (bars + timeline + minimap + hover, `minPxPerSec`, `dragToSeek`, own
  horizontal scrollbar). `AudioPlayer.vue` keeps only the metrics/download shell and embeds it; the ASR
  result panel gets a player from an object URL of the uploaded file held in `App.vue` (object URLs are
  now revoked on replacement/unmount - they were leaking before).
- Karaoke word sync landed in Phase 8 (steps 40-44, closed 2026-11-04). The seam is `WaveformPlayer`'s
  `timeupdate` emit + `segments` prop; offline ASR tab only, live transcription stays excluded (its lines
  carry client wall-clock timestamps, not audio-relative ones).

## Pending user inputs

- PnC no longer needs a hosted export: the HF model is already ONNX. Downloading it (210 MB) needs the
  user's permission.

## Discovered facts

- Silero VAD already exists in C# (Nemotron only): `ISileroVadEngine { Reset(); ContainsSpeech(float[], float) }`, `SileroVadGate.ShouldDropChunk`. Per-window probabilities now exposed via `GetProbabilities`/`FlushProbabilities`/`FrameSamples`/`FrameDurationMs`, windowed by `Services/VadWindowStream.cs` (pure logic, carries a partial window across calls).
- No PnC or diarization exists. `TranscriptionSegment` has no speaker field; `AudioTranscriptionRequest` has `EnableVad`, `IncludeSegments`, `MinSegmentDurationSeconds`.
- Engines routed by `model.Engine` string (`AsrTranscriberRouter`, `WorkerTranscriptionService`); config in `src/SharpAudio.Api/config.json` (`models`, `asrModels`).
- NeMo.cpp PnC/Sortformer ship GGUF only; ONNX export needed for Sortformer (decision locked). PnC now uses
  the published HF ONNX instead, so no export step.
- Sortformer v2: 4 speakers, 80 ms frames, 16 kHz mono, 128 mels (25 ms/10 ms), Q8 GGUF ~147 MB.
- Stable Audio: HF `lsb/stable-audio-3-small-music-onnx`; graphs `text_encoder_q4` (3 chunks), `dit_q4` (4 chunks), `decoder_q4` (1 chunk), `number_conditioner`; tensor names NOT documented (step 17). Latent `(1,256,T_lat)`, cross-attn `(1,257,768)`, global cond `(1,768)`, local-add `(1,257,T_lat)`, padding mask `(1,T_lat)`, decoder out `(1,2,T_lat*4096)`. Licenses: Stability Community License + Gemma Terms; attribution required.
- Reference demo with full pipeline: https://github.com/lsb/stable-audio-3-small-music-onnx (404 - not public, so sampler semantics must be derived from `config.json`).

### Step 6 PnC ONNX facts (punct_cap_seg_en.onnx, ORT 1.20.1 CPU EP)

- HF files (all six downloaded to `out_refs/punctuation_fullstop_truecase_english/`):
  `config.yaml` 302 B, `pipeline.py` 883 B, `requirements.txt` 11 B, `README.md` 16.8 KB,
  `spe_32k_lc_en.model` 587,902 B, `punct_cap_seg_en.onnx` 209,532,928 B. No export step
  needed, and nothing is committed to the repo.
- Graph: opset `ai.onnx:17`, 716 nodes, graph name `torch_jit`, no external data.
- Single input `input_ids` int64 with dynamic batch/seq dims. Four outputs, **already
  argmaxed inside the graph** — C# does not compute argmax:
  `pre_preds` int64 `(batch, seq)`, `post_preds` int64 `(batch, seq)`, `cap_preds` bool
  `(batch, seq, 16)`, `seg_preds` bool `(batch, seq)`. Dummy batch-1 forward at 256 tokens
  gives `(1,256)`, `(1,256)`, `(1,256,16)`, `(1,256)`.
- `cap_preds` dim 16 is a fixed padding equal to `MaxPieceLength` for this vocab (max piece
  length 16), so C# must read the padded rows and ignore ids beyond the piece length.
- Labels from `config.yaml`: `pre_labels: ["<NULL>", "¿"]`, `post_labels: ["<NULL>",
  "<ACRONYM>", ".", ",", "?"]`. `pre_labels` are applied by the collector even though the
  config comment says they are not used. Cap and seg have no label list — they are booleans.
- Windowing (reference `punctuators`): `max_length` 256 minus 2 for BOS/EOS = 254 tokens per
  segment; first segment has no overlap, later ones start at `previous stop - overlap`
  (default 16, model config 32); each segment sent as `[BOS] + ids + [EOS]`, batch padded
  with `pad_id`, predictions sliced `[1:length-1]`.
- Collector rules: drop `overlap / 2` at the start (unless first segment) and at the end
  (unless last); per token per character — pre-label before the first char, cap per char,
  post-label after the last char, ACRONYM appends a period after every char, SBD finalizes
  the sentence at the last char. Word space comes from the `▁` prefix. Note this contradicts
  the locked plan bullet "SBD shifted right by one for casing" (a NeMo.cpp fact); step 8
  must use the verified rule.
- Input must be pre-lowercased and unpunctuated: feeding punctuation in echoes it
  (`hello, world.` -> `Hello,, World.,`), so pre-cleaning is the engine's job.
- Parity: the C#-mirrored label application reproduces the reference pipeline exactly for
  `hello world the quick brown fox jumped over the lazy dog` -> `Hello world, the quick
  brown Fox jumped over the lazy dog.`; other reference outputs: `i live in the u.s.a. and
  it is a radio comedy programme` -> `I live in the U.s.a. and it is a radio comedy
  programme.`, `mr smith went to washington dc on tuesday` -> `Mr. Smith went to Washington,
  D.C. on Tuesday.`
- `punctuators` pulls ~50 packages including torch, so the C# engine reimplements the
  dataset windowing and collector rather than depending on it.
- Spike scripts: `tools/pnc/spike_onnx_io.py` (IO names/shapes/dtypes + dummy forward) and
  `tools/pnc/spike_forward.py` (encode, forward, apply labels). `onnx.GraphProto` has no
  `external_data` attribute and no `opset` field (use `ModelProto.opset_import`); ORT
  `io.type` returns `tensor(int64)`/`tensor(float)`/`tensor(bool)`, not bare names.

### Step 8 engine facts (collector rules verified against `punctuators`)

- Dataset windowing: `maxTokens = max_length - 2` (254); first window has no overlap;
  `adjusted = start - (inputIndex == 0 ? 0 : overlap)`; `stop = min(adjusted + maxTokens,
  ids.Count)`; segment = `[BOS] + ids + [EOS]` padded with `pad_id`; predictions sliced
  `[1:length-1]`.
- Collector window trimming: `overlap / 2` dropped at the start of every window except the
  first and at the end of every window except the last.
- Per piece: space before the piece when it starts with `▁` and output is non-empty;
  `charStart = 1` for those pieces else 0; **pre label applies at `charStart`**, so it also
  applies to word-initial pieces (the earlier "before the first character" wording was
  incomplete).
- `cap_preds` is indexed by the absolute character index inside the piece string, so the
  `▁` marker keeps its own slot.
- ACRONYM appends a period after every character; otherwise the post label is appended at
  the last character. The literal `<ACRONYM>` string is never written to output.
- **SBD flush happens after the post label is written**, so post punctuation lands inside
  the sentence it belongs to. Confirmed empirically with ORT 1.20.1 + sentencepiece +
  punctuators on `hello world this is a test it works fine`.
- `config.yaml` has no `pad_id`/`unk_id` keys; the reader defaults them to 0, and defaults
  `max_length` 256 / `overlap` 16 (model config says 32, reference `infer()` default 16).
- Flow-list parsing must be quote-aware: a label that is itself a comma (`","`) was being
  dropped by naive `Split(',')`.
- Byte-fallback pieces (`<0xNN>`) would be emitted literally by the collector; the shipped
  vocab has no byte pieces, so this stays a documented limitation.
- `IPncPredictor` keeps ORT out of the pure logic, so unit tests run with fake predictions.

### Step 7 tokenizer facts
- Model: `1-800-BAD-CODE/punctuation_fullstop_truecase_english` (Apache-2.0), 6L/512 transformer, SentencePiece
  unigram vocab 32000 (unk 0, bos 1, eos 2), published ONNX `punct_cap_seg_en.onnx` (210 MB).
- Four heads: punctuation (per subword), SBD, true-case (per character, N predictions per token where N = max
  subword length), punctuation-conditioned embeddings. SBD is shifted right by one for casing. ACRONYM class
  predicts per-character periods. `max_length` 256 (512 positional embeddings), overlapping subsegments
  (overlap default 16, dataset default 32). Input must be pre-lowercased and unpunctuated.
- Labels from `config.yaml`: `post_labels` `["<NULL>", "<ACRONYM>", ".", ",", "?"]`; `pre_labels` are not
  actually used. Nothing hardcoded.
- Tokenizer semantics (parity with `sentencepiece`, 34/34 corpus + 400 randomized cases, and now 13 golden
  cases in C#): normalization = collapse ASCII space runs + trim only (no NFKC, no case folding, no accent
  stripping); split on ASCII space; per-word DP with `\u2581` prepended; maximize total score; ties -> first
  in vocab order; no matching piece -> unk (score 0, consumes one char); consecutive unknowns collapse into
  one unk; `Encode` returns pieces grouped per word (BOS/EOS added by the pipeline).
- Special pieces (`<unk> <s> </s> <pad>`) are kept out of the trie so they can never match input text:
  literal `<s>` encodes as `\u2581 <unk> s <unk>`, which `sentencepiece` confirms. Byte pieces are
  candidates only when `ByteFallback` is true and are not inserted into the trie (a byte piece can collide
  with a normal piece on the same first byte); this vocab has no byte pieces, so byte fallback is covered
  by unit tests only. A byte piece consumes 1 byte, not the length of its `<0xNN>` name.
- `MaxPieceLength` excludes special pieces and counts a byte piece as 1 (16 in the real vocab).
- Performance shape: flat `List<TrieNode>` with lazily allocated `Dictionary<byte, int>` children (most
  nodes are leaves), precomputed per-piece byte lengths, and `best`/`choice` DP buffers reused across
  words in one call.
- The `.model` protobuf `type` field is sparse in this file (only four entries carry one) and the TrainerModel
  enum values conflict with the runtime `SentencePiece` enum, so special pieces are located by name and the
  type is used only to skip pieces that can never match text.
- Golden test gate: `tests/SharpAudio.Api.IntegrationTests/Support/PncModelTestGate.cs` (env
  `PNC_TOKENIZER_MODEL`), mirroring `AsrModelTestGate`. Model file is not committed; run with
  `PNC_TOKENIZER_MODEL=/tmp/spe_32k_lc_en.model`.
- Spike: `tools/pnc/spike_tokenizer.py` (reference implementation the C# port is checked against).

### Step 17 tensor names (ORT 1.20.1 CPU EP - all 4 graphs load AND run)

| Graph | opset | inputs | outputs |
|---|---|---|---|
| `text_encoder_q4` | 21 | `input_ids` (1,256) int64, `attention_mask` (1,256) int64 | `last_hidden_state` (1,256,768) float |
| `dit_q4` | 21 | `x` (1,256,t_lat), `t` (1) float, `cross_attn_cond` (1,257,768), `global_embed` (1,768), `local_add_cond` (1,257,t_lat), `padding_mask` (1,t_lat) bool | `out` (1,256,t_lat) float |
| `decoder_q4` | 21 | `latents` (1,256,t_lat) float | `audio` (1,2,8192*s1) float |
| `number_conditioner` | 20 | `seconds` (1) float | `embedding` (1,1,768) float |

- `MatMulNBits` x84 / x184 / x25 and `GatherBlockQuantized` x1 (text encoder embedding table) execute on the CPU EP in 1.20.1 - no ORT bump needed.
- Decoder output dim is the symbolic `8192*s1`; measured `t_lat=16 -> 65536`, i.e. output length = `t_lat * 4096` (`t_lat = 2*s1`).
- `number_conditioner` returns `(1,1,768)`: squeeze to `(1,768)` for `global_embed`, and append as token 257 to the
  `(1,256,768)` text encoder output to build `cross_attn_cond` `(1,257,768)`.
- `t` is the raw noise fraction in [0,1], not a logsnr (settled 2026-11-01): the graph feeds `t` straight into
  a sinusoidal time embedding (Unsqueeze, Mul by an exponent table, Cos, Concat with the sine half), so a
  logsnr must be converted first. Counter-golden proves the two readings differ: `t=0.5` raw is
  `c6bb5c4466f0791d`, `t=0.5` read as logsnr (`t_eff=0.437823`) is `67d56b2252895201`.
- `padding_mask` True = valid/kept (settled 2026-11-01). Polarity cannot be read from the graph output — rotary
  position embeddings make rows position-dependent even with constant input — so it was settled by exposing the
  gate node `mul_354` `(1,16,80,64)`: all True has no zero positions, all False zeroes all 16 latent rows with
  memory intact, only position 0 True zeroes 1-15. No `Where` consumes the mask; it is a multiplicative gate on
  the attention operand. The 64 memory tokens are always valid because `Concat(ones[1,64], padding_mask)`
  hard-codes them. C# cannot expose an intermediate node, so the committed test pins polarity by construction.
- `padding_mode: "learned"` in `config.json` means `attention_mask` is meaningful, not decorative.

### Step 19 golden values (schedule + sampler, committed 2026-11-01)

- Reference: `tools/music/spike_golden_values.py` in the spike image. Golden inputs come from an integer
  formula (`((k * 7919 + 104729 + offset) % 1000003) / 1000003.0 * 0.08 - 0.04`, float32) rather than a
  seeded RNG, because numpy's PCG64 cannot be reproduced in C#. The session must pin
  `intra_op_num_threads = 1` (`SessionOptions { IntraOpNumThreads = 1 }`) or parallel reduction order changes
  the bits and the checksums are not reproducible from C#.
- Schedule (steps 8, anchor -6.2, end 2.0, rate 0): `0.956893, 0.925137, 0.873091, 0.792959, 0.680733,
  0.542752, 0.397885, 0.268941`. `t_lat`: 10 s -> 174/712704, 30 s -> 388/1589248, 384 s -> 4200/17203200.
- DiT checksums (T_lat 16, deterministic inputs, all-valid mask): `50b6a063e14c1e46, 8b2b211167a99794,
  c2550db33540ef76, 49ce365d3a3a6704, d070cbe21355275c, ee41435b7bb5ba90, ff45977825aff5e6,
  e750286dda2721ed`; masks at t=0.5: all-valid `c6bb5c4466f0791d`, all-masked `a299075d597bd91d`, only
  position 0 valid `c094e8aaa1dd5a5b`.
- Pure arithmetic (no ONNX): ramp `76612b9d13d5a99e`, offset 1 `593fdc2193073c51`, offset 2
  `6ff9d72aadbe19a8`, pingpong step `e9435609ce5c7904`.
- The reference rounds `t` to 6 decimals before casting to float32, so the C# test must round too — the
  unrounded double lands on a different float32 and a different checksum (`67d56b2252895201` vs
  `c1a6aa2851635bfc`).
- Gate: `tests/SharpAudio.Api.IntegrationTests/Support/MusicModelGate.cs` (`MUSIC_MODEL_DIR`), bundle not
  committed. `MusicModelDefinition.Assets` carries the catalog-relative paths, so the gate checks those
  (`onnx/dit_q4.onnx`), not a bare filename. Verified against the real bundle: unit 286/286, integration
  Passed 32 / Failed 0 / Skipped 18, wiki check 236 mapped files.

### Step 18 tokenizer (committed 2026-11-02)

- `Microsoft.ML.Tokenizers.BpeTokenizer` has no byte fallback, so a custom BPE is required. Reuses the
  existing `ITokenizer` from `SharpAudio.Core/Services/Pnc/ITokenizer.cs`; implementation is
  `src/SharpAudio.Core/Services/Music/GemmaBpeTokenizer.cs`, reference is `tools/music/spike_tokenizer.py`
  (checked against `tokenizers.Tokenizer.from_file`, which is why `tokenizers==0.21.0` was added to
  `Dockerfile.spike`; `transformers` is not installed).
- Reference facts: vocab 256000, merges 580604, byte_fallback True, fuse_unk True, ignore_merges False,
  unk 3, pad 0, bos 2, eos 1, max piece length 31 (special pieces excluded), tokenizer_class
  GemmaTokenizer, post_processor adds no special tokens.
- Byte fallback resolves to a `<0xNN>` piece, not `chr(byte)`: byte 0 -> 217, 23 -> 240, 32 -> 249, 127 ->
  344, 174 -> 391, 195 -> 412. A `chr()` lookup fails for bytes 0, 23 and 32 (no character piece). Every
  byte 0-255 has a hex piece, so `fuse_unk` never fires; 0 merges involve a hex piece.
- Pipeline order: the `Replace` normalizer runs *before* the `Split` pre-tokenizer, so nothing is left to
  split on and the whole normalized text is one sequence. Word grouping must be recovered from the ▁ marker
  in the pieces. normalize-first matches the reference on every realistic prompt; split-first differs on all
  of them.
- Merge rule: lowest-rank adjacent pair applied to *every* occurrence — matches on `aa aa` -> [6499,
  28811] and `th th` -> [489, 580]. Whole-sequence fast path agrees with greedy on pure marker runs (2-29).
- Known divergence: input already made of vocab pieces (`▁ ` + 25 markers) -> reference [139, 162],
  normalize-first [164]. Cannot occur in a prompt, so the committed test asserts only samples where the two
  agree.
- Golden encodings (all match the reference) are in
  `tests/SharpAudio.Api.IntegrationTests/GemmaBpeTokenizerGoldenTests.cs`, gated by `MusicModelGate` on the
  asset `tokenizer/tokenizer.json`. Byte-fallback cases assert `ƹ` -> [415, 402] (a character absent from
  the vocab) and `<0x17>` piece text.
- Gotcha: a C# `\xNN` escape consumes following hex digits, so `"a\x17b"` reads as U+017B + 'b' and the
  byte-fallback assertion fails. Use `\u0017` when the escape is followed by a hex-digit letter.
- Verified: build clean, unit 286/286, integration Passed 35 / Failed 0 / Skipped 18 with the bundle
  mounted, wiki check 238 mapped files.

### Step 20 engine (committed 2026-11-02)

- User decisions locked for this step: schedule convention is upstream `sigmoid(-logsnr)` with `steps + 1`
  points and forced endpoints (so step 19's goldens were recaptured); the padding mask is the real one
  (effective_len + headroom, clamped to `t_lat`), not all-valid; noise is an injectable source so the
  golden test feeds the ramp; the engine returns interleaved stereo `float[]` plus sample rate, with WAV
  encoding left to step 24.
- `src/SharpAudio.Core/Services/Music/StableAudioEngine.cs` + `MusicBundleConfig.cs` (reads the bundle's
  `config.json`, ONNX file per graph derived from `graphs[*].manifest`) + `LatentNoiseSource.cs`.
- Graph contract facts the engine must handle: the text encoder applies **learned padding** inside the
  graph, so a real attention mask is required and an all-ones mask gives a different tensor (counter-
  golden `77d7b6313eb5f0ad` vs `5ed91f16fb82ff93`); the decoder has **no Clip node**, so the engine clamps
  to [-1, 1]; the padded latent tail decodes to garbage, so the engine zeroes it after decoding.
  `local_add_cond` is the inpaint path and is zeros, shape `(1, 257, t_lat)` — its second dimension is the
  conditioning sequence length, not the latent length.
- **The decoder is stochastic by construction**: `node_RandomNormalLike_30` feeds `node_Mul_32` whose other
  input `val_20` is an initializer with max abs 0.010000 (not zero), and the node is reachable from the
  graph output. Repeated runs on the same session differ, and fresh sessions agree within a process but
  differ across processes. So no decoder checksum is assertable; the committed test asserts the three
  reproducible graphs plus what randomness cannot affect (length 131072, all in [-1, 1], masked tail exactly
  0) and the clamp mapping on deterministic inputs (`d131d54f2997d3e2` ramp, `f2472cd2017ca63d` constant
  2.0, `265342a6c2642b30` constant -2.0).
- Headroom arithmetic: `int(5.0 * 44100 / 4096) = 53`. 10 s -> latent 174, effective 108, valid 161;
  30 s -> 388/323/376; 384 s -> 4200/4135/4188. `latent - effective` is about 64.6, so the clamp to the
  latent never fires for a real duration — it is a guard.
- Rounding: `t` must be the raw float32 cast of the schedule point. Rounding to 6 decimals changes the
  float32 for points 1-6, so the graph goldens are captured from unrounded values; `MusicScheduleGoldenTests`
  asserts separately that C#'s `Math.Exp` produces the same float32 as numpy's for the nine points, so a
  divergence names its own cause. The step must be evaluated in float32 throughout — Python doubles give a
  different checksum for `1.0 - t_next`.
- Mask checksum convention: the reference checksums the mask through the same function it uses for tensors
  (after `astype(float32)`), so the C# test encodes bools as 1.0/0.0, not as bytes.
- Committed engine goldens at t_lat 16 / valid 13 / seconds 10, prompt "a piano and strings over a slow
  beat", noise = ramp keyed on call index (call 0 = initial latent): text encoder `5ed91f16fb82ff93`,
  global_embed `2e6bc9c327011869`, cross_attn_cond `7f74f06515835127`, padding mask `4d0f0fa16a8ea4cb`;
  per-step dit/x: `3c80a43940f66fef`/`fe01c338fe896612`, `34800bf7d78c9f9c`/`6f746f3411f950bb`,
  `916542b9022b93bc`/`9fdaf811ed3e1d84`, `c8a16fc0ac97fbeb`/`4752851ad8493168`,
  `16c36722f1cc3989`/`3951adbe837116bf`, `d78447fdf40838ce`/`0f27889ca8f9e4f5`,
  `a25aeab81aee8136`/`1c04dce6163f1f27`, `6f71dcc0334aea90`/`4087c2e95b7f33cf`.
- Timings (container, 12 CPU): session load 0.8 s, text encoder 0.65 s, number conditioner ~0 s, t_lat 16
  loop 9.3 s + decoder 0.45 s. A full pipeline at t_lat 174 is ~32 s, too slow to commit, so the committed
  test uses t_lat 16 (~10 s).
- Verified: build clean, unit 295/295, integration Passed 41 / Failed 0 / Skipped 18 with the bundle
  mounted and Passed 29 / Skipped 30 without it, wiki check 242 mapped files.

### Step 21 catalog (committed 2026-11-02)

- Asset list is exactly what an ORT session needs: each graph's `.onnx` plus the external `.data` files its
  initializers reference, `config.json`, `tokenizer/tokenizer.json`, and the three license texts. The
  `*_chunks.json` manifests are **not** assets — `tools/music/probe_required_files.py` loads all four graphs
  without them, and `MusicBundleConfig` derives the ONNX file name from the manifest name rather than reading it.
- License texts are assets because attribution ships with the bundle (the agreement requires a copy of itself,
  a retained `NOTICE`, and prominent "Powered by Stability AI").
- License terms read from the bundle: Stability AI Community License — research/non-commercial free, commercial
  allowed but requires registration at stability.ai/community-license, and terminates above US$1,000,000 annual
  revenue. Gemma Terms of Use apply to the text encoder (`LICENSE_GEMMA.md`, `NOTICE`).
- Notice is printed at startup for `SERVER_MODE` including music, and `docs/MODELS.md` gained a Stable Audio 3
  Small Music entry. `IMusicModelCatalog` is registered in `Program.cs`; the worker still resolves its own
  catalog in its own process (step 23 wires the proto/handler).
- Repo: `https://huggingface.co/lsb/stable-audio-3-small-music-onnx`, 16 default asset paths.
- Verified: build clean, unit 300/300 (5 new catalog tests), integration unchanged (41/18 with bundle, 29/30
  without), wiki check 244 mapped files.

### Step 22 generator/pool (committed 2026-11-02)

- Clamping ownership: the generator owns request policy (task caps from `MusicWorkerOptions`), the engine owns
  the graph's own range (`number_conditioner` 0-384). Order is task cap first, engine range second, so a
  duration inside both ranges passes through unchanged.
- `MusicWorkerOptions` gained `MaxSteps` (default 64) and three pure resolvers: duration (0 -> 30 s default,
  else min with the 384 s cap), steps (0 -> 0, meaning "leave the bundle default to the engine"), seed (0 ->
  random, else as-is). `MusicWorkerProxyGenerator` now calls the same resolvers, so the worker route and the
  in-process route resolve a request identically.
- The generator trims to the requested duration per channel because the engine returns the whole padded latent
  (headroom 5 s); upstream does the same with `cut_to_seconds_total` (default True). Trim length is
  `seconds * sampleRate * channels`, so a 10 s request is 1764000 PCM bytes, not the padded latent.
- `WavAudioUtils.EncodeFloatAsWav` is the repo's first interleaved float -> PCM16 writer. Bug found: it ended
  with the mono helper hardcoded to 16 kHz, so a stereo 44.1 kHz WAV reported 1 channel; it must call the RIFF
  writer with its own `sampleRate`/`channels`. `EncodeMono16kWav` is the same loop with `channels = 1`.
- `MusicGeneratorRouter` dispatches by `model.Engine` and cannot reach warmup through `IMusicGenerator` (which
  has no warmup member), so it resolves the handler and casts to `IEngineWarmer<MusicModelDefinition>`.
- In-process music mode is now wired in `Program.cs` (pool + generator + router + `IdleMonitorService`), so
  `MusicWorkerOptions.Enabled = false` is a supported configuration; the wiki previously said music was
  worker-only. Router gets the proxy as its fallback when the worker route is enabled.
- Verified: build clean, unit 311/311 (11 new generator facts), integration unchanged (29/30 without bundle),
  wiki check 248 mapped files.

### Step 23 worker handler (committed 2026-11-02)

- `music.proto` needed no change (field numbers are append-only and already covered model identity +
  generation parameters); the "music" `WorkerProcessManager` key was already registered by step 22's DI wiring.
  What landed is the handler: `MusicWorkerHandler` in Core (model resolution, request policy, proto mapping)
  so it is testable with a fake catalog/generator, and `WorkerMusicService` is RPC dispatch plus the idle record.
- The worker re-applies the same resolvers rather than trusting the proxy: re-resolving an already-resolved
  value is idempotent, so a worker that receives raw values cannot disagree with the in-process route.
- Testable shape was decided with the user: handler in Core + thin worker service, unit test only (no gated
  integration test — a full pipeline run is ~32 s at the real latent length).
- `WorkerServiceBase.BuildHealthCheck` gained an optional report-only active-model-key provider, because the
  music handler runs through the shared `IMusicEnginePool` and the base's single-active pool cannot name it.
  Report-only: it does not change eviction. `WorkerHost` gained `configureOptions` so a task with its own
  config section binds it from the same source as the API.
- The music worker `Program.cs` now registers catalog + pool + generator + handler and binds
  `MusicWorkerOptions`; `MusicWorkerHandlerTests` (5 facts) and `WorkerServiceBaseTests` (3 facts) cover it.
- Bug found by running the container, not by tests: `MusicGeneratorRouter` was registered only as
  `IMusicGenerator`, so `IdleMonitorService` (which takes the concrete router) could not resolve it and
  startup threw "No service for type MusicGeneratorRouter". Both music branches now register the router as
  itself and alias the interface, matching TTS/ASR, and warmup routes through the router in both.
- Verified: build clean, unit 319/319 (8 new facts), integration unchanged (29/30 without bundle), wiki check
  251 mapped files. Container runs verified for `SERVER_MODE=music` in both modes (license notice + idle
  monitor + listening), and the published music worker performs the `READY:50251` handshake.

### Step 24 endpoint (committed 2026-11-02)

- `MusicResponseEncoder` owns the format policy: WAV always, MP3 only when ffmpeg is present. The endpoint
  asks it rather than deciding for itself, so an unsupported `response_format` is refused **before** a
  generation runs — a refusal after ~30 s of inference would be the wrong order. Availability is an injected
  `Func<bool>` so a test can force it without a binary; the default probe is `FfmpegDecoder`'s `ffmpeg -version`
  check in a `Lazy<bool>`. MP3 shells out to `libmp3lame` with stdout/stderr drained before stdin (same pipe
  order as the decoder, reversed direction); nonzero exit or empty output is `InvalidDataException`, never a
  silent fallback to WAV.
- Validation order at the boundary: prompt required → model in the music catalog → format the encoder can
  actually produce → sanitize (same rule as TTS, so the tokenizer never sees control characters) → cache →
  generate → encode. Metrics in headers (`X-Processing-Time`, `X-Audio-Duration`, `X-RTF`) and `X-Attribution`
  carries the license attribution, because the Community License requires prominent attribution wherever music
  output is served.
- `MusicGenerationRequest` is a class, not a record, so `with` is unavailable — the sanitized request is a new
  instance. `response_format` and `duration` need `[JsonPropertyName]` because the JSON shape differs from the
  C# name.
- `SERVER_MODE` is read through `builder.Configuration` rather than the environment, so a test can inject it.
  The seam that actually works is `WebApplicationFactory.UseSetting`: `ConfigureAppConfiguration` adds the
  source too late, because `Program.cs` reads the value before `builder.Build()`, and the app still saw
  `SERVER_MODE=tts`. Environment variables are a configuration source, so the env var still works for real runs.
- Gated integration test (`MusicEndpointIntegrationTests`, 3 facts): asserts shape rather than checksum, since
  the decoder graph is stochastic. Stereo 44.1 kHz PCM16, data chunk exactly the requested duration (the trim,
  not the padded latent), the metric + attribution headers, a peak above the silence floor, and MP3 when ffmpeg
  is present. Needs `MusicWorkerOptions:Enabled = false` in the factory — otherwise the request routes to a
  worker executable the test image cannot launch — and a stub cache that returns the bundle directory.
- Verified: build clean, unit **330/330**, integration **44 pass / 18 skip** with the bundle (29/33 without),
  wiki check **255** mapped files. `docs/API.md` gained a Generate Music section (parameters, response headers,
  attribution requirement) and a cURL example; `docs/wiki/music.md` gained `response-encoding`, `testing.md` the
  three new test files plus a `music-endpoint-integration-test` section, `backend-architecture.md` the endpoint
  row and the music mention in `/v1/models`.

### Step 25 license shipping (committed 2026-11-02)

- User decision locked for this step: **MP3 stays unavailable in the shipped image**. The minimal static ffmpeg
  build is `--disable-gpl`, and `libmp3lame` is GPL, so the image can *decode* MP3 (LGPL) but cannot encode it.
  The test image has apt ffmpeg with `libmp3lame`/`libshine`, so the MP3 path is still exercised there.
- Consequence for the probe: it must ask `ffmpeg -encoders` for the encoder, not `ffmpeg -version` for the
  binary. A binary-presence probe would advertise MP3 on an LGPL-only image and then fail on the request.
  `HasMp3Encoder(encodersOutput)` is public so the rule is testable without a binary (6 facts in
  `MusicResponseEncoderTests`).
- The agreement itself is committed under `licenses/stable-audio/` (`LICENSE.md`, `LICENSE_GEMMA.md`, `NOTICE`)
  and `COPY`ed into `runtime-music` and `runtime-all`. A link is not enough: the Community License requires a
  copy of the agreement to travel with the model. `.dockerignore` excludes `**/*.md`, so the build context needed
  a `!licenses/**/*.md` negation or the `COPY` would have produced an empty directory.
- Attribution appears in three places: startup output, `docs/MODELS.md`, and `X-Attribution` on every music
  response (rendered by the frontend). `LicenseShippingTests` (2 facts) asserts the files exist, are non-empty,
  that the Dockerfile copies them, and that the negation is present.
- Verified: `docker build --target runtime-music`, license files present in the image, image ffmpeg reports no
  MP3 encoder, wiki check 256 files, unit 333/333, integration 44/18 with the bundle.

### Step 26 frontend music panel (committed 2026-11-02)

- `MusicResult.vue` (metrics row + `WaveformPlayer` + attribution line) and the music panel in `App.vue`; the
  tab switcher renders when more than one task is enabled (`enabledTaskCount`), so a music-only server shows the
  panel with no tabs.
- The client never guesses formats: `GET /api/music-models` reports `supportedResponseFormats` per model, the
  select is populated from it, and `downloadMusic()` uses the same value as the file extension. Attribution is
  read from the `X-Attribution` response header rather than hardcoded, so the license wording lives only on the
  server.
- Real bug found by running the app: `POST /v1/audio/music` returned 500 because the worker failed on
  `text_encoder_q4_chunk_2.data`. The catalog's asset list (`MusicModelCatalog.DefaultPaths`) and `config.json`
  both omitted the third text-encoder chunk. `MusicModelGate.IsBundleEnabled` only checks *declared* assets, so
  the gated tests passed while a real session load failed — an assertion was added to `MusicModelCatalogTests`.
- Second real bug: `GET /api/music-models` was nested inside the `if (mode.Asr)` block, so a music-only server
  never registered it and `MapFallbackToFile` answered it with HTML 200 instead of a 404. Moved into the music
  block; `MusicEndpointTests` now asserts the route answers JSON with the formats the injected probe reports.
- Verified: build clean, unit **334/334**, frontend typecheck + build, wiki check **258** files, and the browser
  flow end to end (Music tab → prompt → Generate → metrics 30.970s / 10.00s / 3.097x, waveform, download, and the
  "Powered by Stability AI" line). Format select showed only `wav`, as the image reports.

### Step 27 wrap-up (committed 2026-11-02)

- Music phase is closed: build clean, unit **334/334**, integration **44 pass / 18 skip** with the bundle and
  **29 pass / 33 skip** without, frontend typecheck + build, wiki check **258** mapped files.
- Docs pass: `docs/wiki/frontend.md` gained the music panel, `MusicResult.vue` in `sections: components`, and the
  music types; `docs/wiki/testing.md` gained the route-registration fact and the `MapFallbackToFile` caveat;
  `docs/wiki/music.md` gained `MusicModelDefinitionResponse.cs` in `domain-model-and-abstractions` (it was
  unmapped, which the wiki check caught); `docs/LLM_WIKI.md` frontend row mentions the music panel;
  `docs/wiki/backend-architecture.md` endpoints table gained `/api/music-models` with the note that each route is
  registered by its own task's block.

## Gotchas

- No local `dotnet`; use `./dotnet.sh`.
- Do not merge features across steps; stop after each step.
- Mixing `ContainsSpeech` (per-call zero-padding) and `GetProbabilities` (carry-over) on one engine instance corrupts the LSTM state: pick one path per utterance.
- No local `silero_vad.onnx`, so engine-level probability tests are gated; `VadWindowStream` + a fake engine cover the logic.
- `VadSegmenter` semantics: the frame that drops below `Offset` is excluded from the span (end exclusive), padding is
  clamped to the audio bounds, gaps shorter than `MinDurationOffMs` merge, spans shorter than `MinDurationOnMs` drop.
  Options are per-call so diarization passes its own thresholds (106 unit tests pass).
- `VadSegmenter` padding can push a span past the end of the buffer, so `VadSpanTranscriber.Slice` clamps to
  the audio length.
- Span transcription runs behind the `SemaphoreSlim(1,1)` in `VadPipeline`, which owns
  `EnginePool<ISileroVadEngine>` and hands the gate to `VadSpanTranscriber` (held for segmentation only);
  the older per-caller gate wording is superseded, and a VAD engine is no longer evicted when the active
  ASR model changes. `VadEndpointer` fires once per silence run and re-arms only when `lastSpeechMs`
  advances.
- `SileroVadGate.LastChunkHadSpeech` is the per-chunk decision the streaming session feeds the endpointer,
  so endpointing does not run the model twice on the same chunk. Endpoint commits take the whole pending
  range (the utterance ended, so the last word is complete); time/punctuation commits still hold back a
  possibly-continuing word.
- `transcription.proto`: VAD request fields are 20-24 (`TranscribeRequest`) and response `segments = 5`;
  audio fields stay at 10-12 so published field numbers are not renumbered. `StreamConfig` gained
  `enable_endpointing = 7` and `stop_history_eou_ms = 8` (the API's configured threshold, forwarded so
  in-process and worker mode behave identically); `TranscribeStreamUpdate` gained `is_endpoint_final = 4`.
- C# collection expressions need an explicit target type (`var pieces = [...]` is CS9176);
  `Assert.Equal(["a","b"], seq.Select(...))` is ambiguous - compare joined strings.
- ORT in this project: `Microsoft.ML.OnnxRuntime.OnnxValue` does not exist (use
  `NamedOnnxValue`), `Tensor<T>` has no `TensorData` (use `Tensor.ToArray()`), and
  `CreateFromTensor` needs a `DenseTensor<T>` rather than a Span.
- `System.Text` (`StringBuilder`) is not in implicit usings; `params` cannot follow an
  optional parameter - use a static fixture array plus a defaulted factory method.
- A source-generated regex needs the containing type to be `partial`, so `WordTimingBuilder` is
  `static partial class`. Proto messages need `using Google.Protobuf;` in a test project to call
  `ToByteArray()` (the generated file's `pb::` alias is not visible outside Core).
- New test files need `namespace SharpAudio.Api.Tests;` to match the existing convention.
- Unit tests are now 160 (15 new step 9 tests); integration baseline unchanged (3 pre-existing
  `ModelHealthTests` failures for models not on disk).
- Testability: `IPncEnginePool` (extends `IDisposable`) and `IPncEngine : IDisposable` exist so
  the decorator can be unit tested with fakes; `PncModelCatalog` takes an optional config path.
  `PncEngine.Apply` is guarded by a lock because the tokenizer reuses its DP buffers.
- PnC models live in a separate `pncModels` config section and catalog, so `/v1/models` and
  `ModelHealthTests` are unaffected. Streaming is left unpunctuated (partial text), documented.
  `PunctuatingTranscriber` is registered only for in-process ASR; in worker mode the same step runs inside
  the worker, so the decorator must not run twice.
- Indexing a 2-D `Tensor<T>` with a single index is read as a flat position and throws
  `IndexOutOfRangeException`; the label outputs here are `[1, sequence]`, so read `[0, i + 1]`.
- **Padding the batch to `MaxLength` changes the predictions** for the real tokens (verified against the
  reference: cap rows differ for `▁hello`, `▁the`, `▁quick`, `▁fox`). The batch must be built at the window
  length, so `PadId` is never used by `Predict`.
- Golden expectations must be the reference run on **engine-cleaned** input: `PncInputCleaner` strips
  punctuation before tokenizing, so `U.S.A.` is scored as `usa` and the engine cannot reproduce the input's
  own dots (`PncInputCleanerTests` already asserts that behaviour).
- `PncModelTestGate` has three gates: `PNC_TOKENIZER_MODEL` (English tokenizer file),
  `PNC_MULTILINGUAL_MODEL` (multilingual `sp.model`) and `PNC_MODEL_DIR` (whole bundle).

### Step 44 word sync wrap-up (committed 2026-11-04)

- Phase 8 is closed: build clean, unit **353/353** (8 new), integration unchanged, frontend typecheck +
  build, wiki check **267** mapped files.
- Word grouping rule (locked): a token whose raw text starts with whitespace begins a new word, otherwise it
  continues the current one; special tokens (`^<\|[^|]*\|>\s*$`) and whitespace-only tokens are skipped, not
  words. `WordTimingBuilderTests` asserts this, so `" hello"` + `"there"` is one word, not two.
- Word ids come from a caller-supplied `firstId`; every place that renumbers segment ids also renumbers word
  ids (`SegmentMerger`, `VadSpanTranscriber`), and `VadSpanTranscriber` shifts word times by `span.Start`
  because Whisper.net's token ticks are relative to the span.
- `WordTimingMapping.ToSegmentProto(segment, includeWords)` lives in Core (not the worker exe) so the proto
  round-trip is unit-testable — same reason as `MusicWorkerHandler`.
- `PncTextApplier` preserves words unchanged with `with`: word text stays raw ASR token text, only segment
  text gains punctuation.
- Wiki: `docs/wiki/asr-engines.md` gained the `word-level-timestamps` section (the header anchor existed
  before the heading did, which the wiki check caught); `testing.md`, `frontend.md` and `pnc.md` updated.
- `docs/API.md` was stale about segments (claimed worker mode returns empty segments); it now documents
  `include_words` and the `words` array, and states that ids run across the whole response.
  `docker-compose.test.yml` mounts `./model-cache` as `/cache` and `./out_refs` as `/refs` and passes the gate
  variables through with `${VAR:-}`; `run-tests.sh` does not pass env vars itself, so the variable must be set
  in the calling shell.
- xunit does not show `Console.WriteLine` at default verbosity — probe output needs
  `--logger "console;verbosity=detailed"`, or run the comparison as a python script instead.
- `WorkerProcessManagerTests.A_dead_worker_is_respawned_on_the_next_request` failed 4 of 5 runs: the exit
  monitor disposes the `Process` handle while another caller still holds the `WorkerProcess`, so
  `IsAlive => !Process.HasExited` threw `InvalidOperationException`. Fixed by recording liveness on the
  wrapper (`_released` + guarded `IsAlive`); 14 consecutive clean runs afterwards, plus a deterministic
  test for the released-handle case.
- `./tests/run-tests.sh` reads only `$1`, so `unit --build` silently ignores `--build`; the test image
  COPYs source at build time, so after source edits rebuild it explicitly
  (`docker compose -f docker-compose.test.yml build unit-tests`) or stack traces show stale line numbers.
- A property body needs an accessor (`get { }`) — statements alone are CS1014.
- `.dockerignore` has `**/*.md`, which also excludes the ASR corpus fixture
  `tests/SharpAudio.Api.IntegrationTests/TestData/test_text.md` read by `AsrTestCorpus`; the negation
  `!tests/SharpAudio.Api.IntegrationTests/TestData/*.md` is required or the test image throws
  `DirectoryNotFoundException`.
- EggEncoder's AAC decoder has scalefactor-band tables only for 44.1/48 kHz (50 and 15 entries) and applies
  them at every sample rate, so a ffmpeg-produced 16 kHz m4a upload failed with
  `InvalidDataException("max_sfb exceeds the number of scalefactor bands...")` — which maps to HTTP 400
  instead of falling back to ffmpeg. Its check is `>=` where ffmpeg uses `>` (`ff_aac_num_swb_128` is 15 at
  both 44100 and 16000), so a valid file is rejected. **The fill-element hypothesis is dead**: a `-bitexact`
  16 kHz file still throws, and a fixture that keeps max_sfb below 15 fails later at Huffman (wrong band
  boundaries for the rate). Fixed by reading `sampling_frequency_index` from the `esds` descriptor in
  `CanDecode` — the gate has to live there, because `CanDecode` is the only hook the registry has for
  fallback (a decode-time throw surfaces as a 400).
- MP4 box offsets that tripped the descriptor walk: `minf` is a plain container (no version/flags), `stsd`
  is a full box plus entry count, the `mp4a` sample entry has **28** fixed bytes before its children, `esds`
  is a full box, and `mdat` is not. Descriptor sizes use the expandable 7-bit-per-byte form, and ES_Descriptor
  / DecoderConfigDescriptor have fixed fields before their children, so a naive tag+size walk lands on
  `objectTypeIndication` instead of DecoderSpecificInfo.
- Piping a heredoc Python script through the shell mangles it (line wrapping injects text into
  f-strings); write the script to a file instead.

## Step log

> Paths in rows 1-9 are as-of that step; service, model, contract and proto files have since moved to
> `src/SharpAudio.Core/`.

| Step | Date | Summary | Files touched |
|---|---|---|---|
| 0 | 2026-10-15 | Created plan, memory, agent file, wiki link, repo-memory pointer | docs/plans/*, .github/agents/sharp-audio-features-builder.agent.md, docs/LLM_WIKI.md |
| 17 | 2026-10-23 | ORT load + dummy-forward spike for the 4 music graphs; IO names/shapes/dtypes recorded; no ORT bump needed | tools/music/spike_ort_load.py, tools/music/requirements.txt, docs/plans/FEATURES_MEMORY.md, docs/plans/FEATURES_PLAN.md |
| 1 | 2026-10-23 | Per-frame VAD probabilities: `VadWindowStream` (whole-buffer + streaming carry-over, zero-padded flush), interface extended, gate fake updated, tests added | src/SharpAudio.Api/Services/VadWindowStream.cs, src/SharpAudio.Api/Services/SileroVadEngine.cs, tests/SharpAudio.Api.Tests/VadWindowStreamTests.cs, tests/SharpAudio.Api.Tests/SileroVadProbabilitiesTests.cs, tests/SharpAudio.Api.Tests/SileroVadGateTests.cs, docs/wiki/asr-engines.md |
| 2 | 2026-10-23 | `VadOptions` appsettings section + pure `VadSegmenter` (hysteresis, padding, gap merge, min-duration) -> `SpeechSpan`; tests added | src/SharpAudio.Api/Options/VadOptions.cs, src/SharpAudio.Api/Services/VadSegmenter.cs, src/SharpAudio.Api/Models/SpeechSpan.cs, src/SharpAudio.Api/Program.cs, src/SharpAudio.Api/appsettings.json, tests/SharpAudio.Api.Tests/VadSegmenterTests.cs, docs/wiki/asr-engines.md |
| 3 | 2026-10-23 | `VadEndpointer` mirroring NeMo.cpp (hysteresis + stop-history, fire-once, re-arm, Force/Reset); tests added. Streaming wiring deferred to step 5 | src/SharpAudio.Api/Services/VadEndpointer.cs, tests/SharpAudio.Api.Tests/VadEndpointerTests.cs, docs/wiki/asr-engines.md |
| 4 | 2026-10-23 | Engine-independent VAD spans: `VadSpanTranscriber` + `SpanTranscription`, Whisper VAD path, `WithOverrides` request overrides, `EncodeMono16kWav`, proto VAD fields + response segments, worker/proxy wiring, `silero_vad.onnx` asset, `SupportsVad` true for Whisper; tests + docs | src/SharpAudio.Api/Services/VadSpanTranscriber.cs, src/SharpAudio.Api/Models/SpanTranscription.cs, src/SharpAudio.Api/Services/WhisperAsrTranscriber.cs, src/SharpAudio.Api/Services/WavAudioUtils.cs, src/SharpAudio.Api/Services/AsrWorkerProxyTranscriber.cs, src/SharpAudio.Api/Services/AsrModelCatalog.cs, src/SharpAudio.Api/Program.cs, src/SharpAudio.Api/config.json, src/SharpAudio.Api/Protos/transcription.proto, src/SharpAudio.Worker.Asr/Services/WorkerTranscriptionService.cs, tests/SharpAudio.Api.Tests/VadSpanTranscriberTests.cs, tests/SharpAudio.Api.Tests/SileroVadProbabilitiesTests.cs, tests/SharpAudio.Api.Tests/SileroVadGateTests.cs, tests/SharpAudio.Api.Tests/AsrModelCatalogTests.cs, docs/wiki/asr-engines.md, docs/wiki/testing.md, docs/API.md, docs/MODELS.md |
| 5 | 2026-10-23 | Endpointing wired into Nemotron `StreamingSession`: gate exposes `LastChunkHadSpeech`, session tracks `_audioElapsedMs`/`_lastSpeechMs`, polls `VadEndpointer` per chunk and commits on endpoint (`CommitSegment(isEndpointFinal)`), `StreamingUpdate.IsEndpointFinal`; `enableEndpointing` threaded through `IAsrTranscriber`/router/proxy/worker (Whisper ignores it), proto `StreamConfig` 7-8 + update field 4, `enable_endpointing` query param (request overrides `VadOptions.EnableEndpointing`, needs VAD), frontend checkbox + `⌁` marker, gate test added (106 pass) | src/SharpAudio.Api/Services/SileroVadGate.cs, src/SharpAudio.Api/Services/NemotronAsrEngine.cs, src/SharpAudio.Api/Services/NemotronAsrTranscriber.cs, src/SharpAudio.Api/Services/WhisperAsrTranscriber.cs, src/SharpAudio.Api/Services/AsrTranscriberRouter.cs, src/SharpAudio.Api/Services/AsrWorkerProxyTranscriber.cs, src/SharpAudio.Api/Services/IStreamingTranscriptionSession.cs, src/SharpAudio.Api/Services/IAsrTranscriber.cs, src/SharpAudio.Api/Protos/transcription.proto, src/SharpAudio.Worker.Asr/Services/WorkerTranscriptionService.cs, src/SharpAudio.Api/Program.cs, tests/SharpAudio.Api.Tests/SileroVadGateTests.cs, frontend/src/types.ts, frontend/src/App.vue, frontend/src/components/LiveTranscription.vue, docs/wiki/asr-engines.md, docs/wiki/frontend.md, docs/wiki/testing.md |
| 6 | 2026-10-25 | Downloaded the published HF ONNX (209.5 MB) + tokenizer + config into `out_refs/` (not committed); recorded graph facts (opset 17, 716 nodes, one `input_ids` int64 input, four already-argmaxed outputs incl. `cap_preds` bool padded to 16 = `MaxPieceLength`), windowing and collector rules, label lists; verified label application reproduces the reference pipeline; spike only, no C# production code | tools/pnc/spike_onnx_io.py, tools/pnc/spike_forward.py, docs/plans/FEATURES_MEMORY.md, docs/plans/FEATURES_PLAN.md, docs/wiki/pnc.md |
| 7 | 2026-10-25 | `ITokenizer` + `UnigramSentencePieceTokenizer` (protobuf `.model` reader, per-word DP max-score with vocab-order tie-break, unk runs merged, name-based special ids); revised after the first pass was not accepted: pieces grouped per word (`TokenWord`), special pieces never match text, `MaxPieceLength` excludes specials, byte-fallback flag, normalization ownership, lazy-children flat trie + reused DP buffers; spike corpus 34/34, 119 unit tests, gated golden test 2/2 (13 cases + word grouping); plan/memory/wiki updated for the Phase C model decision | src/SharpAudio.Api/Services/Pnc/ITokenizer.cs, src/SharpAudio.Api/Services/Pnc/SentencePieceModelReader.cs, src/SharpAudio.Api/Services/Pnc/UnigramSentencePieceTokenizer.cs, tests/SharpAudio.Api.Tests/UnigramSentencePieceTokenizerTests.cs, tests/SharpAudio.Api.IntegrationTests/Support/PncModelTestGate.cs, tests/SharpAudio.Api.IntegrationTests/PncTokenizerGoldenTests.cs, tools/pnc/spike_tokenizer.py, docs/wiki/testing.md, docs/plans/FEATURES_PLAN.md, docs/plans/FEATURES_MEMORY.md |
| 8 | 2026-10-25 | `PncEngine` over pure pieces: `PncModelConfig`, `PncConfigReader` (quote-aware flow lists so a comma label survives), `PncInputCleaner` (engine-owned pre-lowercasing/punctuation strip), `PncWindowPlanner` (`MaxLength - 2`, first window unoverlapped), `IPncPredictor` + `OnnxPncPredictor` (reads the four outputs by name, slices `[1:length-1]`), `PncCollector` (overlap-half trimming, pre label at `charStart`, cap indexed by absolute char index, ACRONYM per-char periods, post label written before the SBD flush); collector rules verified against `punctuators` and confirmed empirically with ORT 1.20.1; 26 new unit tests with fake predictions (145 total), integration baseline unchanged | src/SharpAudio.Api/Services/Pnc/PncModelConfig.cs, src/SharpAudio.Api/Services/Pnc/PncConfigReader.cs, src/SharpAudio.Api/Services/Pnc/PncInputCleaner.cs, src/SharpAudio.Api/Services/Pnc/PncWindowPlanner.cs, src/SharpAudio.Api/Services/Pnc/OnnxPncPredictor.cs, src/SharpAudio.Api/Services/Pnc/PncCollector.cs, src/SharpAudio.Api/Services/Pnc/PncEngine.cs, tests/SharpAudio.Api.Tests/PncConfigReaderTests.cs, tests/SharpAudio.Api.Tests/PncInputCleanerTests.cs, tests/SharpAudio.Api.Tests/PncWindowPlannerTests.cs, tests/SharpAudio.Api.Tests/PncCollectorTests.cs, tests/SharpAudio.Api.Tests/PncEngineTests.cs, docs/wiki/pnc.md, docs/plans/FEATURES_PLAN.md, docs/plans/FEATURES_MEMORY.md |
| 9 | 2026-10-25 | PnC wiring: `PncModelDefinition` + `IPncModelCatalog`/`PncModelCatalog` (reads `pncModels`, optional config path, empty name -> default), `IPncEnginePool`/`PncEnginePool` (lazy per-model engine, last-access, `TryReleaseEngine`), `PncTextApplier` (join sentences, punctuate text and each segment keeping Id/Start/End), `PunctuatingTranscriber` decorator (in-process), worker application after segment merge (worker mode) so it never runs twice, `punctuate`/`pnc_model` form fields, proto fields 25-27, `IModelCache` PnC overload, `config.json` `pncModels` entry, streaming left unpunctuated; 15 new unit tests with fakes (160 total), integration baseline unchanged | src/SharpAudio.Api/Models/PncModelDefinition.cs, src/SharpAudio.Api/Services/Pnc/IPncModelCatalog.cs, src/SharpAudio.Api/Services/Pnc/PncModelCatalog.cs, src/SharpAudio.Api/Services/Pnc/PncEnginePool.cs, src/SharpAudio.Api/Services/Pnc/PncTextApplier.cs, src/SharpAudio.Api/Services/Pnc/PunctuatingTranscriber.cs, src/SharpAudio.Api/Services/Pnc/PncEngine.cs, src/SharpAudio.Api/Contracts/AudioTranscriptionRequest.cs, src/SharpAudio.Api/Services/IModelCache.cs, src/SharpAudio.Api/Services/ModelCache.cs, src/SharpAudio.Api/Services/AsrWorkerProxyTranscriber.cs, src/SharpAudio.Api/Protos/transcription.proto, src/SharpAudio.Api/Program.cs, src/SharpAudio.Worker.Asr/Program.cs, src/SharpAudio.Worker.Asr/Services/WorkerTranscriptionService.cs, src/SharpAudio.Api/config.json, tests/SharpAudio.Api.Tests/PncModelCatalogTests.cs, tests/SharpAudio.Api.Tests/PncTextApplierTests.cs, tests/SharpAudio.Api.Tests/PunctuatingTranscriberTests.cs, tests/SharpAudio.Api.Tests/SpeechEndpointTests.cs, docs/wiki/pnc.md, docs/wiki/backend-architecture.md, docs/wiki/testing.md, docs/API.md, docs/CONFIGURATION.md, docs/plans/FEATURES_PLAN.md, docs/plans/FEATURES_MEMORY.md |
| 10 | 2026-10-26 | PnC frontend + gated engine test: `punctuate` checkbox in the ASR panel and the field added to the FormData payload; `PncModelTestGate` extended with the `PNC_MODEL_DIR` bundle gate; `PncEngineGoldenTests` (the only test that exercises `OnnxPncPredictor` with real weights) found and fixed two bugs — 2-D label tensors read with a single index, and padding the batch to `MaxLength` changing predictions for the real tokens; golden expectations are the reference applied to engine-cleaned text; temporary probe test deleted; wiki pass (new `pnc` section in asr-engines, `pnc-engine-golden-test` in testing, frontend form line, pnc config path + Tests pointer); unit 268/268, integration baseline unchanged, frontend typecheck + build pass | frontend/src/App.vue, tests/SharpAudio.Api.IntegrationTests/PncEngineGoldenTests.cs, tests/SharpAudio.Api.IntegrationTests/Support/PncModelTestGate.cs, src/SharpAudio.Core/Services/Pnc/OnnxPncPredictor.cs, docs/wiki/{testing,asr-engines,frontend,pnc}.md, docs/plans/FEATURES_PLAN.md, docs/plans/FEATURES_MEMORY.md |
| 33 | 2026-10-25 | Phase 7 gate run in the test image: `AudioDecodeBenchmarks` (ffmpeg baseline vs EggEncoder vs NAudio/libsndfile, wav/mp3/flac/ogg/opus x 5/30/60 s, deterministic two-tone fixture encoded by ffmpeg) + `DECODE_VERIFY=1` sample-parity pass. Managed wins or ties on every format except mp3 (1.21x); sample parity within 2 LSB except EggEncoder Opus, which reports 1,323,595 frames against ffmpeg's 1,323,000 (decoder delay not trimmed). Gate passed -> step 35 proceeds. Also fixed a real regression: commit `f5d3b78` put `tests/` in `.dockerignore` while `Dockerfile.tests` COPYs it, so the test image could not build at all. | tests/SharpAudio.Api.Benchmarks/Program.cs, tests/SharpAudio.Api.Benchmarks/SharpAudio.Api.Benchmarks.csproj, Dockerfile.tests, .dockerignore, docs/plans/FEATURES_PLAN.md, docs/plans/FEATURES_MEMORY.md, docs/wiki/testing.md, docs/wiki/asr-engines.md |
| 34 | 2026-10-25 | Decoder abstraction: `IAudioDecoder` (PCM16 mono WAV contract, no resampling), `AudioFormatSniffer` (magic bytes first, extension only when the header is < 12 bytes), `AudioDecoderRegistry` (the only place that knows preference order; ffmpeg first in `Ffmpeg` mode), `AudioDecoderOptions` + env overrides, `FfmpegDecoder` (availability probe, `FixWavHeaderSizes`, drain-before-stdin), `Pcm16MonoAccumulator`. `AudioFormatConverter` static -> instance singleton, same `ToPcm16WavAsync` signature, fast path unchanged | src/SharpAudio.Core/Services/AudioDecoders/{IAudioDecoder,AudioFormatSniffer,AudioDecoderRegistry,FfmpegDecoder,Pcm16MonoAccumulator}.cs, src/SharpAudio.Core/Options/AudioDecoderOptions.cs, src/SharpAudio.Core/Services/AudioFormatConverter.cs, src/SharpAudio.Api/Program.cs, docs/wiki/asr-engines.md |
| 35 | 2026-10-25 | Managed decoders behind the same contract: `EggEncoderDecoder` (default, pure managed, Stream overloads so no temp files) and `NaudioDecoder`. Two API traps: EggEncoder codec statics have no `CancellationToken` overload, and `ReadInterleavedSamples` returns samples PER channel, so only `samples * channels` integers of the buffer are valid. Opus pre-skip is applied inside EggEncoder's own decoder; 595 residual frames are inherent Concentus padding (parity tolerance 960). `libsndfile1` is installed in `runtime-base` (~3.5 MB: 566 kB package + linked libs, already a transitive dependency of `libespeak-ng1`, so the explicit entry costs 0 bytes) so `NAudio` also works in production | src/SharpAudio.Core/Services/AudioDecoders/{EggEncoderDecoder,NaudioDecoder}.cs, Dockerfile, src/SharpAudio.Core/SharpAudio.Core.csproj, tests/SharpAudio.Api.Benchmarks/Program.cs, docs/wiki/asr-engines.md |
| 36 | 2026-10-25 | Minimal LGPL-only static ffmpeg stage (`ffmpeg 7.1.5` tarball, `--disable-everything` + the demuxers/decoders the decode path needs, pipe/file only): 3,594,248-byte statically linked stripped binary, COPYed into `runtime-asr`/`runtime-all` in place of apt ffmpeg. Decode parity vs the apt build verified format-by-format (mp3/flac/ogg/opus/wav byte-identical, m4a matched). AMR dropped (GPL decoders). zlib needed both `zlib-dev` (`.pc` for configure) and `zlib-static` (`libz.a` for `-static`), and `--disable-autodetect` had to come off for pkg-config probing. Measured: asr 471 MB, all 583 MB (~457 MB without ffmpeg) | Dockerfile, docs/wiki/docker-packaging.md, docs/plans/FEATURES_PLAN.md, docs/plans/FEATURES_MEMORY.md |
| 37 | 2026-10-25 | CI size ceiling lowered to the measured post-change numbers: `FFMPEG_LIMIT_MB` 1200 -> 650, `NON_FFMPEG_LIMIT_MB` stays 500, job timeout 25 -> 35 min for the source build; `publish-images.sh` reports the same numbers | .github/workflows/image-size-check.yml, publish-images.sh, docs/wiki/docker-packaging.md |
| 38 | 2026-10-25 | ffmpeg-free decoder unit tests (23, full suite 268/268): sniffer dispatch table, mono/16-bit output contract, fast-path `Assert.Same`, fallback skipped when ffmpeg is missing, unsupported/corrupt errors, flag selection. Real integration bug found and fixed: `-f m4a` is not a known output format (muxer is `ipod`) and `ipod`/`mp4` cannot write to `pipe:1` (must rewrite `moov` at the end), so the test encoder maps `m4a -> ipod` and writes to a temp file with `-y`; 6/6 now pass inside `Dockerfile.tests` | tests/SharpAudio.Api.Tests/AudioDecoderTests.cs, tests/SharpAudio.Api.IntegrationTests/AudioFormatConverterTests.cs, tests/SharpAudio.Api.IntegrationTests/Support/FfmpegTestEncoder.cs, docs/wiki/testing.md |
| 39 | 2026-10-25 | Documentation pass: wiki sections for the decoder registry, the minimal ffmpeg stage and measured sizes, the ffmpeg-free unit tests and the muxer/pipe fix; `docs/API.md` request field, `docs/CONFIGURATION.md` decoder env vars, `docs/TROUBLESHOOTING.md` gotchas, Swagger text; headers regenerated and `wiki-check.sh` run | docs/wiki/{asr-engines,docker-packaging,testing}.md, docs/API.md, docs/CONFIGURATION.md, docs/TROUBLESHOOTING.md, src/SharpAudio.Api/Program.cs, docs/plans/FEATURES_PLAN.md, docs/plans/FEATURES_MEMORY.md |
| 28 | 2026-11-03 | Multilingual PnC tokenizer: the plan's "xlm-roberta BPE" premise was wrong — the asset is a unigram SentencePiece model (`vocab_type: 2`, `tokenizer.json` `model` has only `unk_id` + `vocab`, no merges), so segmentation was already at parity with the step 7 DP. The gap was normalization, read from the rule table embedded in `sp.model` (NormalizerSpec field 3, `nmt_nfkc`, 237,539 bytes = 177,152-byte darts trie / 44,288 units + 60,383-byte null-delimited block). New `SentencePieceNormalizer` (leftmost-longest over UTF-8 bytes, one Unicode character consumed when no rule matches, space-run collapse + trim, identity fallback when the spec carries no table, reference-equivalent trie validation at construction) — 0 mismatches on 1,112,144 strings. Reader returns pieces + normalizer, tokenizer takes an optional normalizer, `PncEnginePool` unchanged. 11 unit tests (345 total), gated golden test 3 facts + 25 cases (65 integration). Plan step 28 wording corrected, wiki pnc/testing sections updated. | src/SharpAudio.Core/Services/Pnc/{SentencePieceNormalizer,SentencePieceModelReader,UnigramSentencePieceTokenizer}.cs, tests/SharpAudio.Api.Tests/SentencePieceNormalizerTests.cs, tests/SharpAudio.Api.IntegrationTests/{PncMultilingualTokenizerGoldenTests.cs,Support/PncModelTestGate.cs}, docker-compose.test.yml, tools/pnc/{spec_fields,facts,verify_trie,fixture_final,fixture_emit,parity_check,fixture_check2,word_groups,emit_golden_cs,ctl_parts,hf_golden}.py, docs/wiki/{pnc,testing}.md, docs/plans/{FEATURES_PLAN,FEATURES_MEMORY}.md |
| 13 | 2026-11-05 | `SortformerEngine` + `OnnxSortformerPredictor` (ORT seam behind `ISortformerPredictor`), `SortformerModelConfig` + block-owning YAML reader (preemphasis default 0.97), peak normalization in float32, `IntraOpNumThreads = 1`, 400 s graph cap with a clear error (user decision, replaces the plan's 600). Mel golden recaptured for the centred window (`789eee94931bfd43`), graph goldens `d941ce4fe2400257` (fixture) and `383fc26fbf6e8edd` (transposed 64x128); mel parity as a pure-arithmetic unit golden, graph parity as a gated integration test (`DiarModelGate`, `DIAR_MODEL_DIR`/`DIAR_TEST_WAV` added to the compose service). Unit **367/367**, integration gate on **31 pass / 36 skip**, wiki check 278 files. Wiki: `diarization.md` Model config + Sortformer engine, `testing.md` Sortformer golden tests, `asr-engines.md` centred-window framing, `CONFIGURATION.md` 400 s. Not committed | src/SharpAudio.Core/Services/Diar/{SortformerEngine,OnnxSortformerPredictor,SortformerModelConfig,SortformerConfigReader}.cs, src/SharpAudio.Core/Options/{MelFrontendOptions,DiarWorkerOptions}.cs, tests/SharpAudio.Api.Tests/{SortformerEngineTests,SortformerConfigReaderTests,MelFrontendGoldenTests}.cs, tests/SharpAudio.Api.IntegrationTests/{SortformerEngineGoldenTests,Support/DiarModelGate}.cs, docker-compose.test.yml, docs/wiki/{diarization,testing,asr-engines}.md, docs/{CONFIGURATION}.md, docs/plans/{FEATURES_PLAN,FEATURES_MEMORY}.md |
| 14 | 2026-11-05 | `DiarSegmenter` (per-speaker column through the existing `VadSegmenter` with `DiarSegmentationOptions`, which needs `ToVadOptions()` because `WithOverrides` only copies onset/offset) + pure `AssignSpeakers` mean-argmax over the covered frames, first speaker wins ties, -1 with no frames. NeMo parity clamp applied on top of the shared segmenter (`Math.Min(span.End, totalSeconds)`) so a trailing open span ends at the duration, not duration + padOffset; `VadSegmenter` left unchanged for ASR. pyannote merge-then-filter order kept, NeMo's `filter_speech_first = 1.0` divergence documented. Golden: 23 segments `caf8708ec9a20a9f`, speakers `922e7d14c9de95cd` (mean-argmax reassigns two short overlaps, so it is not a no-op). Checksum must use `F9` + InvariantCulture to match the Python `%.9f` reference. Unit **378/378** (+11), integration gate on **33 pass / 36 skip**, gate off 29/40, wiki check 282 files. Not committed | src/SharpAudio.Core/{Options/DiarSegmentationOptions.cs,Services/Diar/DiarSegmenter.cs}, tests/SharpAudio.Api.Tests/DiarSegmenterTests.cs, tests/SharpAudio.Api.IntegrationTests/DiarSegmenterGoldenTests.cs, docs/wiki/{diarization,testing}.md, docs/plans/{FEATURES_PLAN,FEATURES_MEMORY}.md |
| RR | 2026-10-26 | Re-review pass over the 17 drift items: doc corrections across the wiki plus `API`/`CONFIGURATION`/`TROUBLESHOOTING`/`LLM_WIKI`/`TEXT_SANITIZATION` (sniffer whole-magic-block rule, error contract, AMR as ffmpeg-only, `AUDIO_DECODER_FALLBACK` default Managed, `VadOptions` table, measured image sizes, moved paths), code fixes (worker liveness on a released handle + deterministic test, unused `using` in `NaudioDecoder`, benchmark `Options` pin, `Program.cs` indentation), `.dockerignore` fixture negation, Dockerfile size comment. Then the AAC gate: `CanDecode` reads `sampling_frequency_index` from the `esds` descriptor and declines out-of-table rates so the registry can fall back, plus three unit tests (gate, registry fallback, decode-time `NotSupportedException`) built on a spec-correct in-memory MP4. Closed the only integration failure: **Passed 29 / Failed 0 / Skipped 18**, unit **274/274**, wiki check 229 files, build clean. Scratch `tmp_probe/` deleted. Nothing committed, so wiki rule 3 still compares `updated:` against the last commit date. | src/SharpAudio.Core/Services/AudioDecoders/{EggEncoderDecoder,NaudioDecoder}.cs, src/SharpAudio.Core/Options/AudioDecoderOptions.cs, src/SharpAudio.Core/Services/WorkerProcessManager.cs, tests/SharpAudio.Api.Tests/{AudioDecoderTests,WorkerProcessManagerTests}.cs, .dockerignore, Dockerfile, docs/{API,CONFIGURATION,TROUBLESHOOTING,LLM_WIKI,TEXT_SANITIZATION}.md, docs/wiki/{asr-engines,backend-architecture,frontend,pnc,testing}.md, docs/plans/{FEATURES_PLAN,FEATURES_MEMORY}.md |
