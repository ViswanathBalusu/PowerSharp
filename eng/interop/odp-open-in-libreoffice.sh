#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Opens OpenDocument presentations in a headless LibreOffice, without repair, and fails when one does not open (T23.22.03, FR-ODP-433, TR-ODP-003).
#
#   eng/interop/odp-open-in-libreoffice.sh <file or folder>... [--password <password>]
#
# The conformance suite writes the documents when POWERSHARP_ODP_OUTPUT names a folder. SOFFICE names the program when it is not on the path.
set -euo pipefail

soffice="${SOFFICE:-}"
if [ -z "$soffice" ]; then
  for candidate in /Applications/LibreOffice.app/Contents/MacOS/soffice "$(command -v soffice || true)" "$(command -v libreoffice || true)" /usr/bin/soffice; do
    if [ -n "$candidate" ] && [ -x "$candidate" ]; then soffice="$candidate"; break; fi
  done
fi

if [ -z "$soffice" ]; then echo "LibreOffice was not found; set SOFFICE." >&2; exit 2; fi

password=()
files=()
while [ $# -gt 0 ]; do
  if [ "$1" = "--password" ]; then password=(--password "$2"); shift 2; continue; fi
  if [ -d "$1" ]; then
    while IFS= read -r -d '' file; do files+=("$file"); done < <(find "$1" -type f \( -name '*.odp' -o -name '*.otp' -o -name '*.fodp' \) -print0 | sort -z)
  else
    files+=("$1")
  fi
  shift
done

if [ ${#files[@]} -eq 0 ]; then echo "There is no .odp, .otp or .fodp file to open." >&2; exit 2; fi
exec python3 "$(dirname "$0")/libreoffice-odf.py" --soffice "$soffice" open ${password[@]+"${password[@]}"} "${files[@]}"
