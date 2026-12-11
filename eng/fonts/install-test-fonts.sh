#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Installs the bundled PowerSharp test font set into a Linux image, such as the LibreOffice and veraPDF container
# images (FR-TST-023, FR-TST-172). It behaves like eng/fonts/install-test-fonts.ps1:
#   - the files come from the corpus store (POWERSHARP_CORPUS_STORE, a directory) when the store copy matches;
#     otherwise from the official URL in corpus/manifest/public-web.json over https, checked against the SHA-256
#     and size in corpus/fonts/test-font-set.json, and written to the store. A mismatch stops the run.
#   - the seven fonts are copied to the system font directory and registered with fontconfig (fc-cache).
#   - verification checks every bundled font (hash and fontconfig registration) and lists unrelated fonts found
#     in the directory; --strict makes those fail the run.
#   - running it again downloads nothing and changes nothing.
#
# Usage: install-test-fonts.sh [--verify-only] [--strict] [--store DIR] [--font-dir DIR]
# Needs: bash 4.4+, jq, curl, sha256sum, stat (GNU coreutils), install, and fontconfig (fc-cache, fc-list) to register fonts.
# Run as root when the default font directory is used (image build steps).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
SET_FILE="$ROOT/corpus/fonts/test-font-set.json"
MANIFEST_FILE="$ROOT/corpus/manifest/public-web.json"

VERIFY_ONLY=0
STRICT=0
STORE="${POWERSHARP_CORPUS_STORE:-}"
FONT_DIR="/usr/local/share/fonts/powersharp-test"

die() {
    echo "$*" >&2
    exit 1
}

while [ $# -gt 0 ]; do
    case "$1" in
        --verify-only) VERIFY_ONLY=1 ;;
        --strict) STRICT=1 ;;
        --store)
            [ $# -ge 2 ] || die "PSFONT001 --store needs a directory"
            STORE="$2"
            shift
            ;;
        --font-dir)
            [ $# -ge 2 ] || die "PSFONT001 --font-dir needs a directory"
            FONT_DIR="$2"
            shift
            ;;
        -h | --help)
            sed -n '3,20p' "$0"
            exit 0
            ;;
        *) die "PSFONT001 unknown argument: $1" ;;
    esac
    shift
done

command -v jq > /dev/null || die "PSFONT001 jq is required to read corpus/fonts/test-font-set.json"
command -v sha256sum > /dev/null || die "PSFONT001 sha256sum is required"
command -v curl > /dev/null || die "PSFONT001 curl is required"
[ -f "$SET_FILE" ] || die "PSFONT002 missing $SET_FILE"
[ -f "$MANIFEST_FILE" ] || die "PSFONT002 missing $MANIFEST_FILE"

# One line per file of the set (the seven fonts and their license texts), tab separated:
# kind, id, sha256, size, official source (from the manifest), family, style, outlines.
# A file whose manifest entry disagrees with the set stops the script.
bundle_lines() {
    jq -r --slurpfile manifest "$MANIFEST_FILE" '
        ($manifest[0].entries | map({key: .id, value: .}) | from_entries) as $entries
        | .fonts[]
        | . as $font
        | ({kind: "font", item: $font}, {kind: "license", item: $font.licenseFile})
        | . as $x
        | ($entries[$x.item.id]) as $e
        | if $e == null then error("PSFONT002 \($x.item.id) is not in corpus/manifest/public-web.json") else . end
        | if ($e.sha256 != $x.item.sha256) or (($e.size | tostring) != ($x.item.size | tostring))
          then error("PSFONT002 \($x.item.id): manifest and font set disagree on SHA-256 or size") else . end
        | [$x.kind, $x.item.id, $x.item.sha256, ($x.item.size | tostring), $e.source, ($font.family // ""), ($font.style // ""), ($font.outlines // "")]
        | @tsv
    ' "$SET_FILE"
}

BUNDLE="$(bundle_lines)" || exit 1

# The bundle is read into arrays once, so the checks below see the same list.
FONT_LINES=()
LICENSE_LINES=()
while IFS= read -r line; do
    case "$line" in
        font$'\t'*) FONT_LINES+=("$line") ;;
        license$'\t'*) LICENSE_LINES+=("$line") ;;
    esac
done <<< "$BUNDLE"

verify_file() {
    # verify_file PATH SHA256 SIZE: true when PATH is a regular file with that size and hash.
    [ -f "$1" ] || return 1
    [ "$(stat -c %s "$1")" = "$3" ] || return 1
    [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$2" ]
}

TMP_DIR=""
cleanup() {
    if [ -n "$TMP_DIR" ]; then
        rm -rf "$TMP_DIR"
    fi
}
trap cleanup EXIT

obtain_file() {
    # obtain_file ID SHA256 SIZE SOURCE: prints the path of a verified copy (store or temporary download).
    local id="$1" sha="$2" size="$3" source="$4"
    local store_path=""

    if [ -n "$STORE" ] && [ -d "$STORE" ]; then
        store_path="$STORE/${sha:0:2}/$sha"
        if verify_file "$store_path" "$sha" "$size"; then
            echo "  store     $id" >&2
            echo "$store_path"
            return 0
        fi
        if [ -e "$store_path" ]; then
            echo "PSFONT003 the store copy of $id does not match; it is replaced by a verified download" >&2
        fi
    fi

    local download="$TMP_DIR/$sha"
    echo "  download  $id from $source" >&2
    curl --fail --silent --show-error --location --proto '=https' --tlsv1.2 --output "$download" "$source"
    if ! verify_file "$download" "$sha" "$size"; then
        rm -f "$download"
        die "PSFONT004 $id: the download from $source does not match the SHA-256 or size in corpus/fonts/test-font-set.json; nothing was installed from it"
    fi

    if [ -z "$store_path" ]; then
        echo "$download"
        return 0
    fi
    mkdir -p "$(dirname "$store_path")"
    mv -f "$download" "$store_path"
    echo "$store_path"
}

if [ "$VERIFY_ONLY" -eq 0 ]; then
    TMP_DIR="$(mktemp -d)"
    echo "Obtaining ${#FONT_LINES[@]} fonts and ${#LICENSE_LINES[@]} license texts"
    declare -A SOURCE_OF=()
    for line in "${FONT_LINES[@]}" "${LICENSE_LINES[@]}"; do
        IFS=$'\t' read -r _ id sha size source _ _ _ <<< "$line"
        SOURCE_OF["$id"]="$(obtain_file "$id" "$sha" "$size" "$source")"
    done

    echo "Installing ${#FONT_LINES[@]} fonts into $FONT_DIR"
    install -d -m 0755 "$FONT_DIR"
    for line in "${FONT_LINES[@]}"; do
        IFS=$'\t' read -r _ id sha size _ _ _ _ <<< "$line"
        target="$FONT_DIR/$(basename "$id")"
        if verify_file "$target" "$sha" "$size"; then
            echo "  kept      $target"
        else
            install -m 0644 "${SOURCE_OF[$id]}" "$target"
            echo "  copied    $target"
        fi
    done

    if command -v fc-cache > /dev/null; then
        fc-cache -f "$FONT_DIR" > /dev/null
    else
        echo "warning: fc-cache is not installed; the fonts are copied but fontconfig does not know them yet" >&2
    fi
fi

echo "Verifying the installed set"
problems=0
bundled_names=" "
for line in "${FONT_LINES[@]}"; do
    IFS=$'\t' read -r _ id sha size _ family style outlines <<< "$line"
    leaf="$(basename "$id")"
    bundled_names+="$leaf "
    target="$FONT_DIR/$leaf"
    if ! verify_file "$target" "$sha" "$size"; then
        echo "missing or changed: $target" >&2
        problems=$((problems + 1))
    fi
    if command -v fc-list > /dev/null && ! fc-list : file | grep -q -F "$target"; then
        echo "not known to fontconfig: $target" >&2
        problems=$((problems + 1))
    fi
    printf '%-22s %-8s %-9s %s\n' "$family" "$style" "$outlines" "$leaf"
done

extras=()
if [ -d "$FONT_DIR" ]; then
    for path in "$FONT_DIR"/*; do
        [ -e "$path" ] || continue
        name="$(basename "$path")"
        case "$bundled_names" in
            *" $name "*) ;;
            *) extras+=("$name") ;;
        esac
    done
fi

total="${#FONT_LINES[@]}"
echo "Bundled fonts verified: $((total - problems)) of $total"
if [ "${#extras[@]}" -gt 0 ]; then
    message="PSFONT005 ${#extras[@]} file(s) in $FONT_DIR are not part of the bundle: ${extras[*]}"
    if [ "$STRICT" -eq 1 ]; then
        problems=$((problems + 1))
        echo "$message" >&2
    else
        echo "warning: $message" >&2
    fi
fi
if [ "$problems" -gt 0 ]; then
    die "PSFONT006 font verification failed with $problems problem(s)"
fi
