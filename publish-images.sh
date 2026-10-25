#!/bin/bash
# wiki: docker-packaging#build-and-dev-scripts
# Build (and optionally push) one image per Dockerfile runtime stage, then print a size table.
# Usage: ./publish-images.sh [--registry NAME] [--prefix NAME] [--push] [--stages "tts asr music diar all"]
# The image repo is <registry>/<prefix>, defaulting to fhrozen/sharp-audio; each stage is tagged
# audio-<stage>, matching the commented services in docker-compose.yml.
# Examples:
#   ./publish-images.sh                                   # build all 5 stages, no push
#   ./publish-images.sh --push                            # build + push to fhrozen/sharp-audio
#   ./publish-images.sh --stages asr                      # build the ASR stage only
#   ./publish-images.sh --registry registry.example.com --push

set -e

RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m' # No Color

REGISTRY="fhrozen"
PREFIX="sharp-audio"
STAGES="tts asr music diar all"
PUSH=false

while [ $# -gt 0 ]; do
    case "$1" in
        --registry) REGISTRY="$2"; shift 2 ;;
        --prefix)   PREFIX="$2"; shift 2 ;;
        --stages)   STAGES="$2"; shift 2 ;;
        --push)     PUSH=true; shift ;;
        -h|--help)  sed -n '3,11p' "$0"; exit 0 ;;
        *) echo "${RED}Unknown argument: $1${NC}" >&2; exit 1 ;;
    esac
done

cd "$(dirname "$0")"

# Per-stage ceilings used by CI (see .github/workflows/image-size-check.yml); kept here so local
# runs report the same numbers the pipeline enforces. The aspnet base is ~240 MB. ffmpeg is now a
# 3.6 MB static build from the ffmpeg-build stage instead of Ubuntu's apt package, which pulled
# ~490 MB uncompressed (LLVM/Mesa/libplacebo/libflite/libcodec2 for optional filters). Measured
# after the change: 471 MB (asr) and 583 MB (all), against ~457 MB for the stages without ffmpeg.
limit_for_stage() {
    case "$1" in
        asr|all) echo 650 ;;
        *)       echo 500 ;;
    esac
}

# Normalizes the value `docker images` prints (B/kB/MB/GB) to whole MB so the numbers here match
# what you see in `docker images` / `docker system df`, not the compressed `inspect .Size`.
size_mb() {
    docker images "$1" --format '{{.Size}}' | awk '{
        s = $0; gsub(/ /, "", s);
        match(s, /[0-9.]+/); v = substr(s, 1, RLENGTH); u = substr(s, RLENGTH + 1);
        if (u == "GB") v *= 1024; else if (u == "kB") v /= 1024; else if (u == "B") v /= 1048576;
        printf "%d", v
    }'
}

built=()
for stage in $STAGES; do
    tag="${REGISTRY}/${PREFIX}:audio-${stage}"
    printf '%bBuilding %b (target runtime-%s)...%b\n' "$BLUE" "$tag" "$stage" "$NC"
    docker build --target "runtime-${stage}" -t "$tag" .
    built+=("$tag")
    if [ "$PUSH" = true ]; then
        printf '%bPushing %b...%b\n' "$GREEN" "$tag" "$NC"
        docker push "$tag"
    fi
done

echo
printf '%b\n' "${BLUE}Image sizes (per-stage limits: 500 MB, 650 MB for the ffmpeg stages)${NC}"
printf '%-45s %12s %s\n' "IMAGE" "SIZE_MB" "STATUS"
over=0
for tag in "${built[@]}"; do
    stage="${tag##*audio-}"
    limit=$(limit_for_stage "$stage")
    mb=$(size_mb "$tag")
    if [ "$mb" -gt "$limit" ]; then
        status="over limit ${limit}"
        over=$((over + 1))
    else
        status="ok"
    fi
    printf '%-45s %12s %b\n' "$tag" "$mb" "${status}${NC}"
done

if [ "$over" -gt 0 ]; then
    echo
    printf '%b%b\n' "$RED" "${over} stage(s) exceeded their limit.${NC}"
    echo "Run 'docker history --no-trunc <tag>' to see which layer grew."
    exit 1
fi
