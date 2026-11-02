---
wiki: docker-packaging
topic: Docker packaging, image stages and dev/build scripts
covers:
  - Dockerfile
  - Dockerfile.tests
  - Dockerfile.frontend
  - Dockerfile.spike
  - docker/**
  - dotnet.sh
  - dotnet.ps1
  - frontend.sh
  - generate-cert.sh
  - publish-images.sh
sections:
  image-stages:
    - Dockerfile
    - Dockerfile.tests
    - Dockerfile.frontend
    - docker/mkcert/Dockerfile
    - docker/mkcert/entrypoint.sh
  build-and-dev-scripts:
    - dotnet.sh
    - dotnet.ps1
    - frontend.sh
    - generate-cert.sh
    - publish-images.sh
  spike-image:
    - Dockerfile.spike
updated: 2026-11-02
---

# SharpAudio Wiki — Docker Packaging

> Linked from [docs/LLM_WIKI.md](../LLM_WIKI.md).

## Image stages

Multi-stage `Dockerfile`, 6 selectable final images sharing a common `runtime-base` stage:
`docker build --target runtime-tts|runtime-asr|runtime-music|runtime-diar|runtime-all -t <tag> .`
(omitting `--target` builds `runtime-all`, the last/default stage). `backend-build` publishes
`SharpAudio.Api`, `SharpAudio.Worker.Tts`, `SharpAudio.Worker.Asr`, `SharpAudio.Worker.Music` and
`SharpAudio.Worker.Diar` with `-r linux-x64 --self-contained false` (workers with
`/p:UseAppHost=true`, since `WorkerProcessManager` spawns them as executables), and `Dockerfile.tests`
restores the whole `SharpAudio.slnx` so the new worker projects are part of the test image too.
`-r linux-x64` is also on the five `dotnet restore` calls — with `--self-contained false`, which is
required because `restore -r` otherwise defaults to a self-contained graph and pulls the runtime pack.
That restriction only limits RID-aware packages (`Microsoft.ML.OnnxRuntime`); `Whisper.net.Runtime`
still copies native libs for all 10 supported RIDs because its `PackageCopyToOutput` ItemGroups are
gated on the target framework (`Contains('-')`) rather than the RID, so `backend-build` prunes every
`runtimes/<rid>` except `runtimes/linux-x64` after publishing (~49 MB on the current image). Publish
calls also pass `/p:DebugType=none /p:DebugSymbols=false /p:GenerateDocumentationFile=false` to keep
`.pdb` and the XML doc files (overridden from `true` in `SharpAudio.Core`/`SharpAudio.Api`) out of the
outputs.
`runtime-base` installs `libespeak-ng1`/`espeak-ng-data` (Kokoro) + `libgomp1` (Whisper.net's
native `ggml-cpu` library needs OpenMP) + `libsndfile1` (the P/Invoke target of the `NAudio` decoder
flag, ~3.5 MB with its linked deps — the only native library the image carries for decoding, since
the default EggEncoder path is pure managed). `libsndfile1` is already a transitive dependency of
`libespeak-ng1`, so the explicit entry costs 0 bytes and only documents the decoder dependency. `runtime-asr`/`runtime-music`/`runtime-diar`/`runtime-all`
set `ENV LD_LIBRARY_PATH` to include each worker's `runtimes/linux-x64` — **required** for
Whisper.net's native libs to load at all (see "Known fixes" below); `runtime-asr`/`runtime-all` also
carry `ffmpeg` for the decode fallback (see the next paragraph; universal audio input format support
is documented in [docs/wiki/asr-engines.md](asr-engines.md)). Each stage sets its own
`<Section>__ExecutablePath` and `SERVER_MODE` (`tts`/`asr`/`music`/`diar`/`all` — see
[worker-core.md#server-mode-values](worker-core.md#server-mode-values)). Worker outputs are copied
with `COPY --from=backend-build --chmod=755` instead of a `RUN chmod +x`, so the exec bit is set
inside the COPY layer rather than creating an overlayfs copy-up layer. `docker-compose.yml` passes
through `SERVER_MODE` + `AsrWorkerOptions__*`/`MusicWorkerOptions__*`/`DiarWorkerOptions__*` env vars
and has commented example services for single-purpose deployments using the matching stage. It also
maps an optional HTTPS port (`HOST_HTTPS_PORT:HTTPS_PORT`, both default `5769`) and mounts
`./certs:/certs:ro` plus `Kestrel__Certificates__Default__Path`/`Password` env vars (only meaningful
once `HTTPS_PORT` is set) - see `./generate-cert.sh` and the "HTTPS / TLS" section of
`docs/CONFIGURATION.md` for the self-signed LAN-hostname cert flow; `Program.cs` auto-redirects
HTTP → HTTPS once `HTTPS_PORT` is set.

Used Docker's native `--target <stage>` mechanism (not a build `ARG` + `FROM runtime-${ARG}`
trick) — the standard, better-supported idiom for "one Dockerfile, multiple selectable final
images".

### Minimal ffmpeg stage

Ubuntu's apt `ffmpeg` was the single largest layer in the ASR image: 411 MB of the 1.19 GB total,
most of it pulled transitively for optional filters nobody uses (143 MB LLVM, 43 MB Mesa, 33 MB
libavcodec). The `ffmpeg-build` stage replaces it with a source build on `alpine:3.21` — pinned
`FFMPEG_VERSION=7.1.5` tarball (`.tar.xz`, so `xz` is needed), `--enable-static --disable-shared
--disable-doc --disable-debug --disable-gpl --disable-version3 --disable-nonfree` (LGPL only),
`--disable-everything` plus only the demuxers/decoders the decode path needs, `pipe`/`file`
protocols only, no network, no ffprobe/ffplay. The result is a 3.59 MB statically linked, stripped
binary that `runtime-asr` and `runtime-all` copy with `COPY --from=ffmpeg-build --chmod=755`.
Decode parity against the apt build was verified format-by-format (mp3/flac/ogg/opus/wav byte-identical,
m4a matched), so the `mov` demuxer and the `aac`/`alac` decoders must stay in the component list.
AMR is deliberately absent: its decoders are GPL and excluded by `--disable-gpl`.

The same `--disable-gpl` decision has a consequence for music that is worth stating: `libmp3lame` is GPL,
so the shipped binary can *decode* MP3 but cannot *encode* it. `MusicResponseEncoder` answers `mp3` only
when ffmpeg is present and the encoder is actually built with the lame encoder, so the music image serves
WAV; MP3 works in `Dockerfile.tests`, which installs apt ffmpeg (that build has `libmp3lame` and `libshine`,
verified with `-encoders`). Encoding is not added to the minimal build because the LGPL posture is a locked
decision for this phase.

Two build gotchas recorded during verification: `zlib` needs **both** packages — `zlib-dev` ships the
`zlib.pc` file `configure` uses to find it, `zlib-static` ships the `libz.a` that
`--extra-ldflags=-static` links against — and `--disable-autodetect` must stay off, because
pkg-config probing only runs when autodetect is on.

Measured after the change (`docker images`, uncompressed): `runtime-asr` 471 MB, `runtime-all` 583 MB,
~457 MB for the stages without ffmpeg. `publish-images.sh` and
`.github/workflows/image-size-check.yml` enforce the same ceilings: 500 MB, 650 MB for the ffmpeg
stages.

`libsndfile1` is installed in `runtime-base` for the `NAudio` decoder flag (it arrives anyway as a
transitive dependency of `libespeak-ng1`, so the measured stage sizes do not change); the default
EggEncoder path needs nothing installed. `Dockerfile.tests` installs both apt `ffmpeg` and
`libsndfile1` because the decode gate compares the managed decoders against the full ffmpeg build.

### License texts in the image

The Stability AI Community License requires a copy of the agreement to *ship with the model*, not merely be
linked, so `licenses/stable-audio/` (`LICENSE.md`, `LICENSE_GEMMA.md`, `NOTICE`) is committed and copied into
`runtime-music` and `runtime-all` at `/app/licenses/stable-audio`. The same three files are also model assets,
so a warmed cache holds them next to the weights — the committed copies exist because attribution must survive
an offline or air-gapped run where nothing is downloaded. `.dockerignore` excludes `**/*.md` from the build
context, so `!licenses/**/*.md` is the negation that makes the COPY possible.

Attribution appears in three places, all required by the terms: the committed texts above, the startup notice
printed when the music task is registered (see [backend-architecture.md](backend-architecture.md#request-flow)),
and `X-Attribution: Powered by Stability AI` on every music response plus the frontend notice
(see [music.md](music.md#response-encoding)).

### Frontend image

`Dockerfile.frontend` is a separate two-stage image (`frontend-deps` → `frontend-check`) so the
Vue toolchain can be checked on hosts with no node/pnpm: `frontend-deps` copies
`package.json`/`pnpm-lock.yaml`/`pnpm-workspace.yaml` and runs
`pnpm install --ignore-scripts --no-frozen-lockfile` (the lockfile is not authoritative - see
[docs/wiki/frontend.md](frontend.md)), and `frontend-check` layers the install plus the source
and runs `pnpm run build` (`vue-tsc && vite build`) as its entrypoint. `COREPACK_HOME` is pinned
to `/opt/corepack` and copied between stages so the pnpm binary is cached in the image instead of
re-downloaded at runtime; `corepack enable pnpm` is repeated in the final stage because those
symlinks belong to that stage's filesystem. `node:24-alpine` is also the base of the main
`Dockerfile`'s `frontend-build` stage, whose `dist/` output is copied into the API image's
`wwwroot`.

### Spike image

`Dockerfile.spike` is the Python parity/reference image (`python:3.12-slim`, pinned
`onnxruntime`/`onnx`/`protobuf`/`sentencepiece`/`numpy`/`tokenizers` installed inside the image only —
nothing is installed on the host). `tokenizers` is what the Gemma BPE spikes check themselves against;
`transformers` is deliberately not installed, so `tools/music/spike_tokenizer.py` reimplements the
pipeline from `tokenizer.json` alone and the two are compared. `tools/` and `out_refs/` are mounted
read-only at run time rather than
`COPY`ed, because `.dockerignore` excludes both, so the image stays small and the spikes run against
the same bundle the gated tests use. It is the only way the `tools/music/` and `tools/pnc/` spikes may
run; see [docs/wiki/testing.md](testing.md#running-tests).

### Build and dev scripts

- `dotnet.sh` — the Docker-based `dotnet` wrapper this repo standardizes on, since there is no local
  `dotnet` CLI in the dev environment. It runs the SDK image with the workspace mounted and passes
  arguments straight through, so `./dotnet.sh build SharpAudio.slnx` behaves like `dotnet build`.
  `dotnet.ps1` is the Windows equivalent.
- `frontend.sh` — the pnpm equivalent of `dotnet.sh`: runs `corepack pnpm` on `node:24-alpine`
  with `frontend/` mounted, the corepack cache in `.docker-cache/corepack`, and the same
  uid/gid mapping. `./frontend.sh install`, `run typecheck`, `run build`; `run dev` also
  publishes Vite's port (`-p 5173:5173`) and passes `--host 0.0.0.0` so the dev server is
  reachable from the host. The pnpm store is deliberately not mounted - pnpm falls back to
  `node_modules/.pnpm-store` when its store would land on a different filesystem than the bind
  mount, so `frontend/node_modules` (gitignored) is the dependency cache.
- `generate-cert.sh` — produces the self-signed LAN-hostname cert that `docker-compose.yml` mounts at
  `/certs`; pairs with the `Kestrel__Certificates__Default__*` env vars described above.
- `publish-images.sh` — builds each `runtime-*` stage and tags it `audio-<stage>` (matching the
  commented compose services), with `--registry`/`--prefix` (default `fhrozen/sharp-audio`), optional
  `--push`, `--stages`, and a closing size table that exits non-zero when a stage exceeds its ceiling
  (500 MB for `tts`/`music`/`diar`, 650 MB for the `ffmpeg` stages — the same numbers
  `.github/workflows/image-size-check.yml` enforces).
- `docker/mkcert/` — an alternative cert source: a small image that runs `mkcert` and emits the
  CA + leaf files the compose service expects, for teams that already trust `mkcert` rather than a
  hand-generated self-signed cert.
- `Dockerfile.tests` — the image `tests/run-tests.sh` builds and runs inside, which is the only place
  the ffmpeg and native-library fixes above are actually exercised. It installs apt `ffmpeg` (the full
  build, as the decode gate's baseline) + `libsndfile1`. It copies `SharpAudio.Core` first (the shared
  library the API and both worker executables depend on), then the test projects, so restore is
  layer-cached; note the image COPYs source at build time, so new test files only appear after a
  rebuild — for quick local verification run `./dotnet.sh test <csproj>` directly. `.dockerignore`
  must not exclude `tests/` for this to work: commit `f5d3b78` added it there while `Dockerfile.tests`
  COPYs it, which made the test image unbuildable.

## Known fixes

1. **Whisper.net native library load failure** (`"Cannot load the library... PInvokeError:
   Success"`): `Whisper.net.Runtime` ships native `.so` files under `runtimes/<rid>/` instead of the
   standard `runtimes/<rid>/native/` layout, so sibling dependencies (`libggml-*.so`) aren't found
   without help. Fixed via the `LD_LIBRARY_PATH` `ENV` above (installing `libgomp1` alone was
   necessary but insufficient). Confirmed fixed in both in-process and full worker mode.
2. **Whisper.net requires exactly 16kHz mono input, no internal resampling**: `WhisperAsrEngine`
   calls `WavAudioUtils.ResampleToMono16kWav(wavBytes)` before handing audio to Whisper.net
   (mirrors what Nemotron's pipeline already did). Without this, any non-16kHz source (e.g. Kokoro
   at 24kHz, Supertonic at 22050Hz) throws `NotSupportedWaveException`.
3. **ffmpeg stdout-pipe WAV headers**: piping ffmpeg's WAV output through a non-seekable
   `pipe:1` makes it write placeholder `0xFFFFFFFF` RIFF/data chunk sizes — see
   [docs/wiki/asr-engines.md](asr-engines.md)'s "Universal audio input format support" section for
   the fix (`AudioFormatConverter` patches the header itself).

## Full detail
See [docs/ASR_IMPLEMENTATION_HISTORY.md#phase-6](../ASR_IMPLEMENTATION_HISTORY.md#phase-6--dockercompose-packaging)
for the complete validation log (exact commands run, both in-process and full-worker-mode test
results).
