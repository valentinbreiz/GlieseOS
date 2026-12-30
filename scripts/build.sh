#!/usr/bin/env bash
# Builds the GlieseOS kernel ISO (ARM64) for a virtual machine: with the serial log it shows and
# with PCI, which a real device must be built without (GlieseOS.csproj says why).
#
#   scripts/build.sh [Debug|Release]
#
# The Cosmos build calls the IL patcher as `cosmos.patcher` on PATH. A patcher
# of another Cosmos version than the packages gives build errors that look like
# code errors, so this script installs the patcher of the version global.json
# pins under .tools/ and puts that folder first on PATH. The global tools of
# the machine are left alone.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CONFIG="${1:-Debug}"
TOOLS="$ROOT/.tools"
OUT="$ROOT/output-arm64"

VERSION="$(sed -n 's/.*"Cosmos\.Sdk"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$ROOT/global.json")"
if [ -z "$VERSION" ]; then
    echo "error: no Cosmos.Sdk version in global.json" >&2
    exit 1
fi

if [ "$(cat "$TOOLS/.cosmos-version" 2>/dev/null || true)" != "$VERSION" ]; then
    echo "Installing cosmos.patcher $VERSION into .tools/"
    rm -rf "$TOOLS"
    dotnet tool install Cosmos.Patcher --version "$VERSION" --tool-path "$TOOLS" \
        --add-source https://api.nuget.org/v3/index.json >/dev/null
    echo "$VERSION" > "$TOOLS/.cosmos-version"
fi

export PATH="$TOOLS:$PATH"

echo "Building GlieseOS ($CONFIG, linux-arm64) against Cosmos $VERSION"
# From the project folder: the ISO stage writes bin/ and obj/ under the current directory.
cd "$ROOT"
dotnet publish GlieseOS.csproj -c "$CONFIG" -r linux-arm64 -p:CosmosEnableUART=true -p:CosmosEnablePCI=true -o "$OUT" --verbosity minimal

ls -l "$OUT/GlieseOS.iso"
