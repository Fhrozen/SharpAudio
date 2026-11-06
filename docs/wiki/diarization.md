---
wiki: diarization
topic: Speaker diarization — project layout, gRPC contract, domain model, worker scaffold, DI wiring
covers:
  - src/SharpAudio.Worker.Diar/**
  - src/SharpAudio.Core/Protos/diarization.proto
  - src/SharpAudio.Core/Models/**
  - src/SharpAudio.Core/Services/**
  - src/SharpAudio.Core/Options/**
sections:
  project-layout:
    - src/SharpAudio.Worker.Diar/SharpAudio.Worker.Diar.csproj
  grpc-contract:
    - src/SharpAudio.Core/Protos/diarization.proto
  domain-model-and-abstractions:
    - src/SharpAudio.Core/Models/DiarModelDefinition.cs
    - src/SharpAudio.Core/Models/SpeakerSegment.cs
    - src/SharpAudio.Core/Models/DiarizationResult.cs
    - src/SharpAudio.Core/Services/IDiarizer.cs
  worker-scaffold:
    - src/SharpAudio.Worker.Diar/Program.cs
    - src/SharpAudio.Worker.Diar/Services/WorkerDiarService.cs
  model-config:
    - src/SharpAudio.Core/Services/Diar/SortformerModelConfig.cs
    - src/SharpAudio.Core/Services/Diar/SortformerConfigReader.cs
  sortformer-engine:
    - src/SharpAudio.Core/Services/Diar/SortformerEngine.cs
    - src/SharpAudio.Core/Services/Diar/OnnxSortformerPredictor.cs
  segmentation:
    - src/SharpAudio.Core/Options/DiarSegmentationOptions.cs
    - src/SharpAudio.Core/Services/Diar/DiarSegmenter.cs
  worker-process-and-di-wiring:
    - src/SharpAudio.Core/Options/DiarWorkerOptions.cs
    - src/SharpAudio.Core/Services/DiarWorkerProxyDiarizer.cs
  model-catalog:
    - src/SharpAudio.Core/Services/Diar/DiarModelCatalog.cs
  engine-pool:
    - src/SharpAudio.Core/Services/Diar/DiarEnginePool.cs
  worker-handler:
    - src/SharpAudio.Core/Services/Diar/DiarWorkerHandler.cs
  speaker-mapping:
    - src/SharpAudio.Core/Services/Diar/SpeakerMapper.cs
  request-wiring:
    - src/SharpAudio.Core/Services/DiarizingTranscriber.cs
updated: 2026-11-06
---

# SharpAudio Wiki — Diarization

> Linked from [docs/LLM_WIKI.md](../LLM_WIKI.md). Diarization assigns a speaker index to each span of
> an audio. The engine, the segmenter, the worker handler, the request field and the frontend labels
> all exist. The frontend files are owned by [frontend.md](frontend.md#speaker-labels), so this wiki
> covers the backend path only.

## Why diarization is its own executable

A `diarize=true` transcription request needs the ASR engine *and* Sortformer loaded at the same time.
`WorkerServiceBase` holds a `SingleActiveEnginePool`, which can only hold one engine per worker
process, so hosting Sortformer inside `Worker.Asr` would evict the ASR engine on every diarize
request. A separate executable keeps the two pools independent.

The model is `nvidia/diar_streaming_sortformer_4spk-v2` (CC-BY-4.0), run as a single forward pass.
Segmentation reuses the existing `VadSegmenter` per speaker and re-derives each speaker by mean argmax;
see [segmentation](#segmentation).

## Project layout

`src/SharpAudio.Worker.Diar/SharpAudio.Worker.Diar.csproj` is a `Microsoft.NET.Sdk.Web` executable
with `Grpc.AspNetCore` and a `ProjectReference` to `SharpAudio.Core`, like the other worker projects.

## gRPC contract

`src/SharpAudio.Core/Protos/diarization.proto` defines `service WorkerDiarization` with `Diarize` and
the shared `HealthCheck`. `speaker_count = 0` means "detect it", capped by whatever the model can
separate. Field numbers are append-only.

The ASR contract gained `speaker = 5` on `TranscriptionSegmentProto` (see
[asr-engines](asr-engines.md#vad-and-timestamp-segments)) so a diarized transcription can carry the
speaker per segment. There are no diar fields on `TranscribeRequest`: the ASR worker process cannot call
the diar worker, so speaker assignment happens API-side in the decorator (see
[request wiring](#request-wiring)).

## Domain model and abstractions

`IDiarizer` is the task interface, `SpeakerSegment` is one speaker turn in audio time, and
`DiarizationResult` carries the segments plus timings. `DiarModelDefinition.MaxSpeakers` is a property
of the model (4 for Sortformer v2), not of the request.

## Model config

`SortformerModelConfig` holds only what the frontend and the graph actually use, and derives the lengths
the code needs from them: hop 160, window 400, 80 ms output frames, and the 400 s cap as
`pos_emb_max_len` (5000 subsampled frames) × 8 × 10 ms. `SortformerConfigReader` reads it from the
checkpoint's `model_config.yaml` without a YAML dependency, taking keys only from the blocks that own
them — the checkpoint repeats `sample_rate`, `window_stride` and `subsampling_factor` in the dataset
blocks with different values, so block ownership is what keeps the reader correct. Preemphasis is a
default (0.97) because the checkpoint config omits it, and `dither` is recorded but unused because NeMo
applies it only when training.

## Sortformer engine

`SortformerEngine` is frontend plus graph wiring, single-owner like the other engines because the
frontend carries left-context state. Two things the graph contract forces: peak normalization before the
frontend (NeMo's offline path scales by `1 / (max + eps)` in float32, so C# computes the scale in float32
too), and the length cap, because `pos_emb_max_len` is a code-level limit rather than a static graph
shape — ORT will happily run 5001 frames and produce garbage, so the engine rejects it with an error
that names the frame count and the limit. `IntraOpNumThreads` is pinned to 1 for the same reason the
music engine pins it: the committed golden checksums depend on reduction order.

`OnnxSortformerPredictor` is the seam the golden tests replace with a fake graph. It transposes the
engine's `[frames][n_mels]` rows into the graph's `(1, n_mels, frames)` layout and passes the frame count
as `features_length`; the 80 ms aggregation happens inside the graph, so the caller sees one row per
output frame.

## Segmentation

`DiarSegmenter` turns frame probabilities into speaker turns. It reuses `VadSegmenter` per speaker column
with `DiarSegmentationOptions` (onset 0.641, offset 0.561, padOnset 229 ms, padOffset 79 ms, minGap 296 ms,
minOn 511 ms), so the hysteresis, padding, gap merge and min-duration filter are the same code the ASR VAD
uses, just with the thresholds Sortformer was tuned on. Those thresholds are model/dataset tuned, not
assumptions, and are passed straight through rather than read from the checkpoint.

Two differences from the ASR path are deliberate:

- **The padded end is clamped to the audio duration.** `VadSegmenter` does not clamp, which is right for
  ASR (a trailing pad can extend past the last frame); NeMo's `diar_segments_from_probs` clamps to the
  total duration, and that also makes a span still active at the end finish at the duration rather than at
  duration + padOffset. `DiarSegmenter` applies `Math.Min(span.End, totalSeconds)` on top of the shared
  segmenter so it matches NeMo exactly, and `VadSegmenter` is left unchanged.
- **Order of the merge and the min-duration filter.** `VadSegmenter` binarizes, pads, merges gaps shorter
  than `MinDurationOffMs`, then drops segments shorter than `MinDurationOnMs` — pyannote's order. NeMo's
  postprocessing config sets `filter_speech_first = 1.0`, which applies min-duration-on before the merge.
  The two agree on the fixture; the difference can matter on other audio, so the shared order is kept and
  the divergence is noted here rather than patched.

Segments are sorted by start time and numbered from a caller-supplied `firstId`, so the caller decides
whether ids continue from an existing list.

`AssignSpeakers` re-derives each segment's speaker as the argmax of the mean frame probabilities over the
frames the segment covers, with the first speaker winning ties. It is not a no-op on the segmenter's own
output: a segment built from one speaker's column can cover a span where another speaker dominates the
mean, so the reference postprocessing re-derives rather than trusting the column the segment came from.

The API-side `SpeakerMapper` is a different rule and is not the same thing: it maps transcription segments
onto diarization turns by overlap, not by frame means.

## Worker scaffold

`Program.cs` parses the worker arguments with the diarization port range (50351), binds
`DiarWorkerOptions`, and runs `WorkerHost`. `WorkerDiarService` stays thin: it records activity, delegates
the work to `DiarWorkerHandler`, and writes failures to stderr before rethrowing, so the worker log names
the failure rather than the gRPC layer.

## Worker process and DI wiring

`DiarWorkerOptions` is the diarization config section with its own executable and port range (50351).
Here the *request* carries the audio, so `MaxSendMessageBytes` is the large limit and the response is a
segment list. `MaxDurationSeconds` (400 s default) caps requestable length because a single forward
pass costs grow with duration, and 400 s is the graph's own limit rather than a policy choice (see
[model config](#model-config)).

`DiarWorkerProxyDiarizer` resolves the keyed `WorkerProcessManager` and `WorkerChannelCache` for the
`diar` key. As with music, there is no in-process implementation yet, so the proxy is the whole path.
It sends the resolved graph file path as `model_path`, which is what `DiarEnginePool` keys on.

## Model catalog

`DiarModelCatalog` is the same shape as the other catalogs: a `diarModels` section in the config file,
with a built-in default when the section is absent. The default is the Sortformer v2 checkpoint, and an
empty model name resolves to it. `MaxSpeakers` belongs to the definition, so a request that asks for more
speakers than the model can separate is capped rather than rejected.

## Engine pool

`DiarEnginePool` wraps the shared `EnginePool` keyed by `engine:name`, which is what the idle monitor and
the health check report. It takes the graph file path rather than the model definition because that is
what the proxy sends. The hosted checkpoint ships no `model_config.yaml`, so the pool builds engines from
`SortformerModelConfig` defaults, which are the checkpoint values.

## Worker handler

`DiarWorkerHandler` is the pipeline the gRPC service calls, mirroring `MusicWorkerHandler`: resolve the
model, record the active key for the health check, cap the speaker count, read the mono wav, check the
duration, run the engine, segment, and map the turns onto the proto response in start order.

The duration check lives here rather than in the engine because the request can override the option per
request, while the engine's own cap is the graph limit and is not overridable.

## Speaker mapping

`SpeakerMapper` gives each transcription segment the speaker of the turn it overlaps most, summing
overlap across turns of the same speaker and giving ties to the lower speaker id. It returns -1 when a
segment overlaps no turn, which is deliberately distinct from 0: 0 means "diarization was not requested",
-1 means "requested but this segment falls outside every turn". `Apply` rebuilds the result so the
transcription record stays immutable.

## Request wiring

`DiarizingTranscriber` decorates the ASR transcriber: it awaits the inner result, skips everything when
the request did not ask for diarization, and otherwise resolves the model, ensures it is cached, calls
`IDiarizer` and applies `SpeakerMapper`. Streaming sessions pass through unchanged.

The decorator is registered as `IAsrTranscriber` and the inner transcriber is registered as itself, so the
decorator can resolve the inner service without resolving itself. Idle tracking reaches only the inner
transcriber, because the Sortformer engine lives in the worker process and is tracked by the worker's own
idle monitor.
