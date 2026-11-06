---
wiki: frontend
topic: Vue 3 frontend app structure and build
covers:
  - frontend/**
sections:
  app-vue:
    - frontend/src/App.vue
  components:
    - frontend/src/components/AppHeader.vue
    - frontend/src/components/AudioFileInput.vue
    - frontend/src/components/AudioPlayer.vue
    - frontend/src/components/LanguageSelector.vue
    - frontend/src/components/LiveTranscription.vue
    - frontend/src/components/ModelSelector.vue
    - frontend/src/components/MusicResult.vue
    - frontend/src/components/ParameterControls.vue
    - frontend/src/components/SpeakerSelector.vue
    - frontend/src/components/StatusMessage.vue
    - frontend/src/components/TextInput.vue
    - frontend/src/components/TranscriptionResult.vue
    - frontend/src/components/WaveformPlayer.vue
  audio-worklets:
    - frontend/src/audio-worklets/pcm-capture-processor.js
  types:
    - frontend/src/types.ts
  build-dev:
    - frontend/vite.config.js
  entry-point-and-presets:
    - frontend/src/main.js
    - frontend/src/env.d.ts
    - frontend/src/preset-texts.ts
updated: 2026-11-06
---

# SharpAudio Wiki — Frontend

> Linked from [docs/LLM_WIKI.md](../LLM_WIKI.md). Covers `frontend/`: structure, components, state
> management, and capability discovery.

Vue 3 + TypeScript, Composition API, no UI framework/router/state library (deliberately minimal).

## App.vue
On mount, fetches `GET /api/server-info` first (`{ ttsEnabled, asrEnabled, musicEnabled, diarEnabled }`);
sets `activeTab` to whichever is enabled (priority TTS → ASR → music). Default local state before
that fetch resolves is all-false plus a `serverInfoLoaded` flag, so
neither panel flashes before the real capabilities are known — a loading placeholder is shown
instead; if the fetch fails, it falls back to TTS-only (the pre-ASR default). If a server reports
no enabled task (misconfiguration), an error message is shown instead of a blank page. Each panel is
wrapped in `v-if="serverInfo.<task>Enabled"` — only the panel(s) the running server actually serves
are ever mounted, matching `SERVER_MODE`.
Then conditionally fetches `GET /api/models` (if `ttsEnabled`), `GET /api/asr-models` (if
`asrEnabled`) and `GET /api/music-models` (if `musicEnabled`). A `.tab-switcher` (one button per
enabled task, gold-accent active underline) is rendered only when more than one task is enabled;
otherwise the single enabled panel shows directly with no tabs. The header
subtitle is computed from `serverInfo` (TTS-only/ASR-only/music wording).

- **TTS panel** (unchanged since pre-ASR): form state (`model`, `speaker`, `language`, `speed`,
  `input`, `quality`) in a `reactive()`, calls `POST /v1/audio/speech` via plain `fetch()`, reads
  metrics from response headers.
- **ASR panel**: `asrForm` reactive (`model`, `language`, `enableVad`, `enableEndpointing`, `punctuate`,
  `diarize`, `file: File | null`); `transcribe()` builds a `FormData` (`file`, `model`, optional `language`, `use_vad`,
  `punctuate`, `diarize`) and `POST`s
  to `/v1/audio/transcriptions`; reads `X-Processing-Time`/`X-RTF`/`X-Audio-Duration`/
  `X-Character-Count` response headers into `transcriptionMetrics`, and the JSON body's `text`
  field into `transcriptionText`. Also renders a `<LiveTranscription>` block for models with
  `supportsStreaming` — see [docs/wiki/asr-engines.md](asr-engines.md) for the streaming
  contract/known issues; `LiveTranscription.vue` handles mic/tab audio capture and the WebSocket
  client itself. `App.vue` additionally keeps an object URL of the uploaded file (`asrAudioUrl`) so the
  result panel can replay it after transcription; object URLs are revoked on replacement and on
  unmount (`revokeObjectUrl`) — previously the TTS blob URL was never revoked.
- **Music panel**: `musicForm` reactive (`model`, `prompt`, `negativePrompt`, `durationSeconds`, `steps`,
  `seed`, `responseFormat`); `generateMusic()` `POST`s JSON to `/v1/audio/music` and reads
  `X-Processing-Time`/`X-RTF`/`X-Audio-Duration` into `musicMetrics` and `X-Attribution` into
  `musicAttribution` — the attribution string comes from the response header rather than a hardcoded
  client string, so the license wording stays in one place (the server). The format select is populated
  from the model's `supportedResponseFormats` as reported by `GET /api/music-models`, never from a
  client-side list: an image whose ffmpeg build cannot encode MP3 must not offer MP3. `downloadMusic()`
  uses the same reported format as the file extension. `musicAudioUrl` is an object URL revoked on
  replacement and on unmount.

## Components
| Component | Purpose | Scope |
|---|---|---|
| `ModelSelector.vue` | Dropdown; prop type loosened to a structural `{ name, displayName }[]` so it's reused for both `TtsModel[]` and `AsrModel[]` | both |
| `LanguageSelector.vue` | Clickable tag list; reused for ASR models' `supportedLanguages`, shows an "Auto-detect" chip when `supportsLanguageAutoDetect` | both |
| `SpeakerSelector.vue` | Clickable tag list | TTS |
| `TextInput.vue` | Contenteditable + presets; box is capped (`max-height: 40vh`) with an internal scrollbar and `white-space: pre-wrap` so multi-paragraph presets scroll inside the panel instead of growing the page | TTS |
| `ParameterControls.vue` | Speed/quality sliders + generate button | TTS |
| `AudioPlayer.vue` | Metrics + download shell; playback is delegated to `WaveformPlayer.vue` | TTS |
| `WaveformPlayer.vue` | wavesurfer.js waveform + transport (see below) | both |
| `AudioFileInput.vue` | `accept="audio/*"` file picker, `v-model="File \| null"` | ASR |
| `TranscriptionResult.vue` | Player + copyable text block + metrics row; reuses `AudioPlayer`'s `.audio-result-metrics`/`.metric`/`.metric-value`/`.metric-label` CSS class names for visual consistency (Vue scoped styles don't cascade cross-component); segment list is capped at `max-height: 40vh` with an internal scrollbar and a sticky copy row; each segment renders as word spans when `words` is present and falls back to plain text otherwise, and shows a per-speaker badge when `speaker` is set (see below) | ASR || `MusicResult.vue` | Metrics row + player + attribution line; the attribution is rendered because the Community License requires it to stay prominent wherever music output is served | music || `LiveTranscription.vue` | Mic/tab audio capture (`getUserMedia`/`getDisplayMedia`), `AudioWorkletNode` PCM16 resampling, WebSocket client for `/v1/audio/transcriptions/stream`; text box is capped at `max-height: 40vh` and auto-scrolls to the newest line while the user is stuck to the bottom | ASR |
| `StatusMessage.vue` | Alert banner, one instance per tab | both |
| `AppHeader.vue` | Title/subtitle | both |

### Waveform player (wavesurfer.js)

`WaveformPlayer.vue` is the one player, embedded by both `AudioPlayer.vue` (TTS) and
`TranscriptionResult.vue` (ASR), so the two tabs share the same visual language.

- Dependency: `wavesurfer.js ^7.12.9` (BSD-3-Clause); types ship in the package, no `@types` needed.
  Import paths that typecheck under `moduleResolution: "bundler"` are `wavesurfer.js` and
  `wavesurfer.js/dist/plugins/{timeline,minimap,hover}.js`.
- Bar visualizer (`barWidth: 3`, `barGap: 2`, `barRadius: 2`, `normalize`, `minPxPerSec: 40`,
  `dragToSeek`) with three plugins: Timeline (second marks, monospace `#666`), Minimap (whole-clip
  overview with the current viewport window), Hover (time label). Dark palette is passed through the
  plugin options because the renderer draws inside a shadow root.
- Time scroller: wavesurfer's own horizontal scroll (`autoScroll` while playing) plus a thin dark
  scrollbar on the host (`::part(scroll)`), so long clips zoom without an external page scrollbar.
  Styling split: the waveform host needs `::part()` (shadow DOM), the plugin containers we pass as our
  own divs are light DOM and reachable with `:deep()`.
- Lifecycle: `create()` on mount, `load(url)`/`empty()` on `audioUrl` change, `destroy()` on unmount.
  `on()` returns an unsubscribe function; listeners cover `ready`, `timeupdate`, `play`, `pause`,
  `finish`, `error`.
- **Karaoke seam**: the component emits `timeupdate` and accepts `segments`; nothing new was needed in the
  player itself — `TranscriptionResult.vue` consumes the emitted clock and highlights the active word. Live
  transcription is excluded (its lines carry client wall-clock timestamps, not audio-relative ones).

### Karaoke word highlighting
`TranscriptionResult.vue` holds a `currentTime` ref fed by the player's `timeupdate`, an `activeWordId`
computed from it, and `isWordActive(word)`; a segment renders as `<span class="word">` per word when
`segment.words` is non-empty, otherwise the plain segment text. The active span is `.word-active`
(gold `#fbbf24`). Word text is the raw ASR token text — punctuation post-processing never rewrites it (see
[asr-engines.md](asr-engines.md#word-level-timestamps)) — and `App.vue` sends `include_words=true` whenever
"Show timestamps" is on.

### Speaker labels
`TranscriptionResult.vue` renders a `S<n>` badge at the start of a segment row when `segment.speaker` is
present and non-negative, coloured from a fixed six-entry palette indexed by `speaker % length` so a speaker
keeps the same colour across the whole transcript. `speakerLabel(segment)` returns null for `undefined` or
`-1` — `-1` means the segment overlaps no diar turn, so there is nothing to label — and the row renders
without a badge in that case. The badge is border/text coloured by `currentColor`, so the border follows the
palette colour without a second lookup.

`App.vue` gets an "Identify speakers" checkbox (shown only when `serverInfo.diarEnabled`) that sends
`diarize=true`. `diarize` implies segments server-side, so `transcribe()` requests `verbose_json` when
either "Show timestamps" or diarization is on; the labels therefore arrive without the timestamps checkbox.

## Audio worklets

`frontend/src/audio-worklets/pcm-capture-processor.js`: `AudioWorkletProcessor` that resamples
captured mono float audio to 16kHz (linear interpolation) and posts raw PCM16 back to the main
thread for the WebSocket send — no WAV/container header, matching the server's expected wire
format.

## Types
`TtsModel`, `SpeakerMetadata`, `SynthesisRequest`, `SynthesisMetrics`, `TextPreset`, `StatusType`,
`AsrModel` (`name`, `displayName`, `description`, `supportedLanguages`,
`supportsLanguageAutoDetect`, `supportsVad`, `supportsStreaming`), `TranscriptionMetrics`
(`processingTime`, `rtf`, `audioDuration`, `characterCount`), `ServerInfo` (`ttsEnabled`,
`asrEnabled`), `StreamMessage` (`type: 'partial' | 'segment' | 'final'`, `text`, optional
`endpoint_final` — true when a segment commit came from trailing silence rather than the
time/punctuation policy), `MusicModel` (`name`, `displayName`, `description`,
`supportedResponseFormats`), `MusicRequest` (`model`, `prompt`, `negativePrompt`, `durationSeconds`,
`steps`, `seed`, `responseFormat`), `MusicMetrics` (`processingTime`, `rtf`, `audioDuration`),
`TranscriptionWord` (`id`, `start`, `end`, `text`, `segmentId`). `TranscriptionSegment` gained
`speaker?` and `words?` — `words` is optional and nullable because only engines with per-token alignment
produce exact timings, so every consumer must handle `null`/empty before rendering word spans.

## Build/dev
`vite.config.js` proxies `/api/*` and `/v1/*` to the backend in dev (WebSocket connections are
**not** proxied by Vite — they connect directly from the browser to `window.location.host`). Build:
`vue-tsc && vite build` → `dist/`, copied into the API's `wwwroot` at Docker build time. Runtime
dependencies are `vue` and `wavesurfer.js` only. There is no node/pnpm on the dev host, so run the
toolchain through Docker: `./frontend.sh install`, then `./frontend.sh run typecheck`
(`vue-tsc --noEmit`), `run build`, or `run dev` (Vite on `http://localhost:5173`) - see
[docs/wiki/docker-packaging.md](docker-packaging.md). CI and `./tests/run-tests.sh frontend` run the
same install + typecheck + build via `Dockerfile.frontend`.

## Entry point and presets

- `frontend/src/main.js` — mounts the app; the only runtime wiring, so it is where a global plugin,
  error handler or telemetry hook would go.
- `frontend/src/env.d.ts` — Vite client types plus the `VITE_*` env-var shape used by the app.
- `frontend/src/preset-texts.ts` — the `TextPreset` content rendered by `TextInput.vue`: 31 languages ×
  3 presets (`quote`, `paragraph`, `script`), copied verbatim from
  `out_refs/supertonic-3/preset-texts.js` (the Supertone/supertonic-3 HF Space) so the texts stay
  byte-identical to the reference; `script` values are multi-paragraph template literals. Adding a
  preset here is the only change needed, no component edit.

## Capability discovery
`GET /api/server-info` drives which panel(s)/tabs are shown; each panel's model list still comes
from its own `/api/models` or `/api/asr-models` call; each ASR model's `supportsStreaming`/
`supportsVad`/`supportsLanguageAutoDetect` flags drive which sub-controls appear for that model.
