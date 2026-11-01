#!/bin/bash
set -e

echo "=========================================="
echo "SharpAudio Docker Test Runner"
echo "=========================================="
echo ""

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
NC='\033[0m' # No Color

# Create test results directory
mkdir -p test-results

# Function to run tests
run_tests() {
    local test_type=$1
    local test_project=$2
    
    echo -e "${YELLOW}Running ${test_type} tests...${NC}"
    echo "----------------------------------------"
    
    if docker compose -f docker-compose.test.yml run --rm "${test_project}"; then
        echo -e "${GREEN}✓ ${test_type} tests passed${NC}"
        return 0
    else
        echo -e "${RED}✗ ${test_type} tests failed${NC}"
        return 1
    fi
}

# Parse command line arguments
TEST_TYPE="${1:-all}"
EXIT_CODE=0

case $TEST_TYPE in
    build)
        echo "Building the whole solution (Core + Api + every worker executable + benchmarks)..."
        run_tests "Build" "build" || EXIT_CODE=$?
        ;;

    unit)
        echo "Running unit tests only..."
        run_tests "Unit" "unit-tests" || EXIT_CODE=$?
        ;;
    
    integration)
        echo "Running integration tests only..."
        echo "Building and starting SharpAudio service..."
        docker compose -f docker-compose.test.yml up -d sharp-audio
        
        echo "Waiting for service to be healthy..."
        sleep 10
        
        run_tests "Integration" "integration-tests" || EXIT_CODE=$?
        
        echo "Stopping services..."
        docker compose -f docker-compose.test.yml down
        ;;
    
    asr-model-tests)
        echo "Running opt-in ASR/TTS circular model tests (real model downloads + real inference)..."
        echo "This does NOT run in CI and is skipped by default; see docs/ASR_IMPLEMENTATION_PLAN.md."
        run_tests "ASR Model" "asr-model-tests" || EXIT_CODE=$?
        ;;
    
    benchmarks)
        echo "Running BenchmarkDotNet benchmarks (optional category, not part of CI)..."
        echo "Set BENCHMARK_FILTER to narrow the run, e.g. BENCHMARK_FILTER='*ModelCache*'."
        run_tests "Benchmarks" "benchmarks" || EXIT_CODE=$?
        ;;

    frontend)
        echo "Running frontend checks (pnpm install + vue-tsc typecheck + vite build)..."
        echo "Runs in node:24-alpine, so no node/pnpm is needed on the host."
        run_tests "Frontend" "frontend" || EXIT_CODE=$?
        ;;

    spike)
        echo "Running a Python parity spike inside the spike image (nothing installed on the host)..."
        echo "Usage: $0 spike <script.py> [args...] - tools/ and out_refs/ are mounted read-only."
        SCRIPT="${2:-tools/music/spike_ort_load.py}"
        shift 2 2>/dev/null || true
        if docker compose -f docker-compose.test.yml --profile spike run --rm spike "/spike/${SCRIPT}" "$@"; then
            echo -e "${GREEN}✓ spike completed${NC}"
        else
            echo -e "${RED}✗ spike failed${NC}"
            EXIT_CODE=$?
        fi
        ;;

    wiki)
        echo "Running wiki header/staleness check (also enforced in CI by WikiHeaderCoverageTests)..."
        echo "This needs git history, so it runs locally only."
        if bash "$(dirname "$0")/../tools/wiki/wiki-check.sh"; then
            echo -e "${GREEN}✓ wiki check passed${NC}"
        else
            echo -e "${RED}✗ wiki check failed${NC}"
            EXIT_CODE=1
        fi
        ;;

    all)
        echo "Running all tests..."
        echo ""

        # Build first so compile failures surface before test failures
        run_tests "Build" "build" || EXIT_CODE=$?
        echo ""

        # Frontend typecheck + build (node:24-alpine, no host node/pnpm needed)
        run_tests "Frontend" "frontend" || EXIT_CODE=$?
        echo ""

        # Run unit tests first
        run_tests "Unit" "unit-tests" || EXIT_CODE=$?
        echo ""
        
        # Run integration tests
        echo "Building and starting SharpAudio service..."
        docker compose -f docker-compose.test.yml up -d sharp-audio
        
        echo "Waiting for service to be healthy..."
        sleep 10
        
        run_tests "Integration" "integration-tests" || EXIT_CODE=$?
        
        echo "Stopping services..."
        docker compose -f docker-compose.test.yml down
        ;;
    
    *)
        echo -e "${RED}Invalid test type: $TEST_TYPE${NC}"
        echo "Usage: $0 [build|unit|integration|asr-model-tests|benchmarks|frontend|spike|wiki|all]"
        exit 1
        ;;
esac

echo ""
echo "=========================================="
if [ $EXIT_CODE -eq 0 ]; then
    echo -e "${GREEN}All tests completed successfully!${NC}"
else
    echo -e "${RED}Some tests failed. Exit code: $EXIT_CODE${NC}"
fi
echo "=========================================="

exit $EXIT_CODE
