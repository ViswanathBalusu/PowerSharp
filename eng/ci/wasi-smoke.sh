#!/usr/bin/env bash
# Runs the published WASI smoke host under wasmtime (T02.05.07, FR-PLT-015).
#
#   bash eng/ci/wasi-smoke.sh <log>
#
# The app sees two directories only: its own, and a temporary one that is opened as /tmp. eng/ci/smoke-report.sh says whether the scenario passed;
# the exit code here is the one of the app.
set -euo pipefail
if [ $# -ne 1 ]; then
  echo "usage: wasi-smoke.sh <log>" >&2
  exit 2
fi
log="$1"
app="$(find "${WASI_APP:-tests/PowerSharp.Smoke.Wasi/bin/Release}" -name dotnet.wasm -path '*AppBundle*' 2> /dev/null | head -n 1)"
if [ -z "$app" ]; then
  echo "There is no AppBundle/dotnet.wasm. Publish tests/PowerSharp.Smoke.Wasi first." >&2
  exit 1
fi

mkdir -p "$(dirname "$log")"
log="$(cd "$(dirname "$log")" && pwd)/$(basename "$log")"
work="$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/wasi.XXXXXX")"
trap 'rm -rf "$work"' EXIT
cd "$(dirname "$app")"
"${WASMTIME:-wasmtime}" run -S http -W max-wasm-stack=8388608 --dir . --dir "$work::/tmp" --env TMPDIR=/tmp -- dotnet.wasm PowerSharp.Smoke.Wasi /tmp 2>&1 | tee "$log"
