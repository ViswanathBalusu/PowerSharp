#!/usr/bin/env bash
# Runs once after the dev container is created (postCreateCommand in devcontainer.json).
set -euo pipefail

cd "$(dirname "$0")/.."

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"

# 1. The SDK that global.json pins. The base image has the .NET 10 SDK; this installs the pinned SDK into $DOTNET_ROOT
#    so that the pin is honoured and every step uses the same SDK as CI.
sdk_version="$(grep -o '"version": *"[^"]*"' global.json | head -n 1 | sed 's/.*"\([^"]*\)"$/\1/')"
if [ -z "$sdk_version" ]; then
  echo "post-create: no SDK version in global.json" >&2
  exit 1
fi
if [ ! -x "$DOTNET_ROOT/dotnet" ] || ! "$DOTNET_ROOT/dotnet" --list-sdks | grep -q "^${sdk_version} "; then
  installer="$(mktemp)"
  curl -sSL https://dot.net/v1/dotnet-install.sh -o "$installer"
  bash "$installer" --version "$sdk_version" --install-dir "$DOTNET_ROOT"
  rm -f "$installer"
fi

# 2. The Rust toolchain. native/rust-toolchain.toml pins the toolchain (spec 02 section 6) once native/ exists.
#    native/ does not exist yet, so this installs rustup with the latest stable toolchain, which spec 26 requires.
if ! command -v rustup >/dev/null 2>&1; then
  curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh -s -- -y --profile minimal --default-toolchain stable
fi
# shellcheck disable=SC1091
. "$HOME/.cargo/env"
if [ -f native/rust-toolchain.toml ]; then
  # Running cargo in native/ makes rustup install the toolchain that the file pins.
  (cd native && cargo --version)
fi

# 3. Restore through the same entry point as CI.
dotnet run tools/Build/Build.cs -- restore
