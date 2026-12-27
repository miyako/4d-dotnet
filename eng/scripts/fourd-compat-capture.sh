#!/usr/bin/env bash
# Captures a real server exchange into contracts/fixtures. Requires a licensed 4D Server.
# Never commit credentials or unredacted cookies; the harness records no credential headers.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
export PATH="$HOME/.dotnet:$PATH"
: "${FOURD_SERVER:?Set FOURD_SERVER to the 4D Server base URL}"
: "${FOURD_USERNAME:?Set FOURD_USERNAME}"
: "${FOURD_PASSWORD:?Set FOURD_PASSWORD}"
OUT="${1:-$ROOT/contracts/fixtures/capture-$(date -u +%Y%m%dT%H%M%SZ).jsonl}"
dotnet run --project "$ROOT/eng/protocol-capture/ProtocolCapture.csproj" -- "$OUT"
echo "Captured to $OUT. Review it, add provenance/version metadata, then update the ledger."
