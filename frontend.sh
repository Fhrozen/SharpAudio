#!/bin/bash
# wiki: docker-packaging#build-and-dev-scripts

# pnpm equivalent of dotnet.sh: runs the frontend toolchain in node:24-alpine for hosts
# without node/pnpm. The corepack binary cache lives in .docker-cache like the NuGet/dotnet
# caches; dependencies cache in frontend/node_modules (gitignored), because pnpm keeps its
# content-addressable store next to the project when a store mount lands on a different
# filesystem than the bind mount.
#
# Usage:
#   ./frontend.sh install              # restore dependencies into frontend/node_modules
#   ./frontend.sh run typecheck        # vue-tsc --noEmit
#   ./frontend.sh run build            # vue-tsc && vite build (output in frontend/dist)
#   ./frontend.sh run dev              # Vite dev server, published on http://localhost:5173
#   ./frontend.sh exec node -v         # any other pnpm subcommand

set -e

RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0K'

IMAGE="node:24-alpine"
USER_ID=$(id -u)
GROUP_ID=$(id -g)

CACHE_DIR=".docker-cache"
mkdir -p "${CACHE_DIR}/corepack"

# Only the dev server needs a published port; install/build/typecheck run to completion.
PORT_ARGS=""
DEV_ARGS=""
if [ "${1}" = "run" ] && [ "${2}" = "dev" ]; then
    PORT_ARGS="-p 5173:5173"
    DEV_ARGS="--host 0.0.0.0"
fi

docker run --rm --user "${USER_ID}:${GROUP_ID}" \
    -v "$(pwd)/frontend:/workspace" \
    -v "$(pwd)/${CACHE_DIR}/corepack:/tmp/.corepack" \
    -w /workspace \
    ${PORT_ARGS} \
    -e HOME=/tmp \
    -e COREPACK_HOME=/tmp/.corepack \
    -e COREPACK_ENABLE_DOWNLOAD_PROMPT=0 \
    "${IMAGE}" corepack pnpm "$@" ${DEV_ARGS}

EXIT_CODE=$?

if [ ${EXIT_CODE} -eq 0 ]; then
    echo -e "${GREEN}✅ Frontend command completed successfully${NC}"
else
    echo -e "${RED}❌ Frontend command failed with exit code ${EXIT_CODE}${NC}"
fi

exit ${EXIT_CODE}
