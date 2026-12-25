#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Encryption of OpenDocument presentations between PowerSharp and the installed LibreOffice, in both directions (T23.25.05, TR-ODP-009):
#
#   eng/interop/odf-encryption-both-ways.sh <folder for the files> <command that runs tests/PowerSharp.Tests and takes --filter>...
#
#   1. PowerSharp encrypts, and LibreOffice opens each file with the password and none with another one.
#   2. LibreOffice encrypts in each of its ODF versions, and PowerSharp opens each file with the password.
#
# SOFFICE names LibreOffice when it is not on the path. The password is that of the test files and protects nothing.
set -euo pipefail

if [ $# -lt 2 ]; then sed -n '4,12p' "$0" >&2; exit 2; fi
here="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$1"
folder="$(cd "$1" && pwd)"
shift
password=powersharp
tests='FullyQualifiedName~Odf.Crypto.LibreOfficeEncryptionTests'
if [ -z "${SOFFICE:-}" ] && [ -x /Applications/LibreOffice.app/Contents/MacOS/soffice ]; then export SOFFICE=/Applications/LibreOffice.app/Contents/MacOS/soffice; fi

echo "PowerSharp to LibreOffice"
rm -rf "$folder/powersharp" "$folder/libreoffice"
POWERSHARP_ODP_OUTPUT="$folder/powersharp" "$@" --filter "$tests.FileOfPowerSharp"
bash "$here/odp-open-in-libreoffice.sh" "$folder/powersharp/encrypted" --password "$password"
if bash "$here/odp-open-in-libreoffice.sh" "$folder/powersharp/encrypted" --password other > "$folder/other-password.txt" || grep -q '^ok' "$folder/other-password.txt"; then
  echo "LibreOffice opened a file with a wrong password:" >&2
  cat "$folder/other-password.txt" >&2
  exit 1
fi

echo "LibreOffice to PowerSharp"
mkdir -p "$folder/libreoffice"
plain="$(find "$folder/powersharp/plain" -name '*.odp' | sort | head -n 1)"
# The values of ODFDefaultVersion: 2 is ODF 1.1, 4 is ODF 1.2, 10 is ODF 1.3; without one it is the newest that LibreOffice writes.
for version in 2 4 10 ''; do
  for format in odp otp; do
    python3 "$here/libreoffice-odf.py" save --as "$format" --password "$password" ${version:+--odf-version "$version"} "$plain" "$folder/libreoffice/version-${version:-newest}.$format"
  done
done
POWERSHARP_LIBREOFFICE_ENCRYPTED="$folder/libreoffice" "$@" --filter "$tests.FilesOfTheInstalledLibreOffice"
