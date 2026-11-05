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
  worker-process-and-di-wiring:
    - src/SharpAudio.Core/Options/DiarWorkerOptions.cs
    - src/SharpAudio.Core/Services/DiarWorkerProxyDiarizer.cs
updated: 2026-11-05
---

# SharpAudio Wiki — Diarization

> Linked from [docs/LLM_WIKI.md](../LLM_WIKI.md). Diarization assigns a speaker index to each span of
> an audio. The engine exists; segmenting, the request field and the frontend are later phases.

## Why diarization is its own executable

A `diarize=true` transcription request needs the ASR engine *and* Sortformer loaded at the same time.
`WorkerServiceBase` holds a `SingleActiveEnginePool`, which can only hold one engine per worker
process, so hosting Sortformer inside `Worker.Asr` would evict the ASR engine on every diarize
request. A separate executable keeps the two pools independent.

The model is `nvidia/diar_streaming_sortformer_4spk-v2` (CC-BY-4.0), run as a single forward pass. A
segment's speaker is the argmax of the mean frame probabilities, and the existing `VadSegmenter` is
reused per speaker (onset 0.641, offset 0.561, padOnset 0.229 s, padOffset 0.079 s, minGap 0.296 s,
minOn 0.511 s).

## Project layout

`src/SharpAudio.Worker.Diar/SharpAudio.Worker.Diar.csproj` is a `Microsoft.NET.Sdk.Web` executable
with `Grpc.AspNetCore` and a `ProjectReference` to `SharpAudio.Core`, like the other worker projects.

## gRPC contract

`src/SharpAudio.Core/Protos/diarization.proto` defines `service WorkerDiarization` with `Diarize` and
the shared `HealthCheck`. `speaker_count = 0` means "detect it", capped by whatever the model can
separate. Field numbers are append-only.

The ASR contract gained `speaker = 5` on `TranscriptionSegmentProto` (see
[asr-engines](asr-engines.md#vad-and-timestamp-segments)) so a diarized transcription can carry the
speaker per segment; the C# `TranscriptionSegment` mapping is done by the engine phase.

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

## Worker scaffold

`Program.cs` parses the worker arguments with the diarization port range (50351) and runs `WorkerHost`;
`WorkerDiarService` implements only `HealthCheck` for now and answers `Unimplemented` for `Diarize`.

## Worker process and DI wiring

`DiarWorkerOptions` is the diarization config section with its own executable and port range (50351).
Here the *request* carries the audio, so `MaxSendMessageBytes` is the large limit and the response is a
segment list. `MaxDurationSeconds` (400 s default) caps requestable length because a single forward
pass costs grow with duration, and 400 s is the graph's own limit rather than a policy choice (see
[model config](#model-config)).

`DiarWorkerProxyDiarizer` resolves the keyed `WorkerProcessManager` and `WorkerChannelCache` for the
`diar` key. As with music, there is no in-process implementation yet, so the proxy is the whole path.
