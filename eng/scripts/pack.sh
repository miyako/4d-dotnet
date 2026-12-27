#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
export PATH="$HOME/.dotnet:$PATH"
OUT="${1:-$ROOT/artifacts/packages}"
mkdir -p "$OUT"
for p in FourD.Core FourD.Maui FourD.Offline FourD.CodeGen FourD.CodeGen.Tool FourD.Maui.Controls FourD.Templates; do
  dotnet pack "$ROOT/src/$p/$p.csproj" -c Release --nologo -o "$OUT"
done
echo "Packages written to $OUT"
