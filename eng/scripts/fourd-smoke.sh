#!/usr/bin/env bash
# Optional real-server smoke test. Skips cleanly when FOURD_SERVER is not set.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
export PATH="$HOME/.dotnet:$PATH"
if [[ -z "${FOURD_SERVER:-}" ]]; then
  echo "fourd-smoke: FOURD_SERVER is not set; skipping real-server smoke test."
  exit 0
fi
: "${FOURD_USERNAME:?Set FOURD_USERNAME when running the smoke test}"
: "${FOURD_PASSWORD:?Set FOURD_PASSWORD when running the smoke test}"
dotnet run --project "$ROOT/samples/ConsoleSample/ConsoleSample.csproj"
