# PptDump: dumping a PowerPoint 97-2003 file

`PptDump` prints the structure of a PPT, PPS or POT file as text: the streams of the compound file, the `Current User` atom, the user-edit chain with every persist directory, the merged persist directory and the record tree of the `PowerPoint Document` and `Pictures` streams. Use it to see what is in a file before changing the reader, to compare a file with the one the writer made from it (record-level round-trip tests, TR-PPT-002, [spec 22](../spec/22-ppt-binary-io.md)) and to attach the structure of a damaged file to a bug report without attaching the file.

## Running it

```bash
dotnet run tools/PptDump/PptDump.cs -- deck.ppt
dotnet run tools/PptDump/PptDump.cs -- deck.ppt --output deck.dump.txt
```

It is a file-based C# app: `tools/PptDump/PptDump.cs` holds the command line and `tools/PptDump/PptDumper.cs` the dump. The tests compile the second file too, and the app reads the internal record reader of the `PowerSharp` assembly, which makes its internals visible to `PptDump` (`InternalsVisibleTo` in `src/PowerSharp/PowerSharp.csproj`).

| Exit code | Meaning |
|---|---|
| 0 | The dump is complete. Diagnostics of the reader (for example PS2204) are part of the dump and do not change the code. |
| 1 | The file is not a readable presentation, or a limit stopped the walk. The dump ends with, or contains, an `[error]` section. |
| 2 | Usage error, or the file cannot be read or written. |

The output goes to the console, or with `--output` to a file as UTF-8 without a byte order mark.

## Format (version 1)

The format is meant for plain text comparison. It is ASCII only, has LF line endings whatever the platform, and contains nothing that depends on the machine, the culture, the clock or the directory of the file (only the file name is printed). The first line is `PptDump 1`; a change that alters existing lines raises the number.

Offsets, record types and masks are hexadecimal with a `0x` prefix and a fixed width (`0x0000002E`, `0x03E8`); counts, lengths, versions and instances are decimal. Names are in double quotes; everything outside printable ASCII, the quote and the backslash is written as `\uXXXX`, so the control characters of `\u0005SummaryInformation` are visible.

| Section | Content |
|---|---|
| header lines | `PptDump 1`, `file: <name>` and `format: Ppt`, `Pps` or `Pot` (from the extension) |
| `[streams]` | the class identifier of the root storage, then every entry of the root storage in storage order with its length and its role (`document`, `current-user`, `pictures`, `summary-information`, `document-summary-information` or `preserved`); the content of a storage is listed below it, indented. A mapped stream that is missing is printed as `absent "<name>"`. |
| `[current-user]` | the header and fields of the `CurrentUserAtom`, or `absent`; a field that the stream is too short to hold ends the list with `truncated: <field>` |
| `[user-edits]` | where the chain starts, then one `edit N` block per user edit, newest first: the header and every field of the `UserEditAtom`, and the `PersistDirectoryAtom` it points at with its entries (`persistId`, count and one `id -> offset` line per object). It ends with `count:` and `chain end:` (`offsetLastEdit 0`, `cycle at <offset>`, the limit of user edits, or why the next atom could not be read). |
| `[persist-directory]` | the directory as the load pipeline builds it: for each persist identifier the entry of the newest user edit wins; each line has the offset, the number of the edit it came from and the name of the record found at that offset |
| `[records PowerPoint Document]`, `[records Pictures]` | the record tree, then `records: <count>` |
| `[diagnostics]` | the diagnostics the reader reported, one per line: code, severity, stream and offset; `none` when there are none |

If `offsetToCurrentEdit` of the `Current User` stream is missing, zero or does not point at a `UserEditAtom`, the dump says so (`start: none (...)`), lists the user edits that a scan of the stream finds (`recovery scan:`), and follows the highest one whose persist directory is where a `PersistDirectoryAtom` starts, the way the recovery of FR-PPT-026 does. The dump reads these structures with plain bounds checks and repairs nothing, so a looping chain or an offset outside the stream appears as it is.

### Record lines

```
<indent><offset> <type name> type=0x<recType> ver=<recVer> inst=<recInstance> len=<recLen><flags>
```

The indent is two spaces per level of nesting; the children of a container follow it. `len` is the length the file states. The flags say what the reader did with the record:

| Flag | Meaning |
|---|---|
| `unknown` | the type is in neither [MS-PPT] nor [MS-ODRAW] as far as the record type table knows (the name is `(unknown)`); PS2205 once per type |
| `misplaced` | the type is known, but not inside this parent; PS2205 once per type |
| `mismatch(expected ver=V inst=I)` | `recVer` or `recInstance` differs from the value the specification requires; PS2206 |
| `clamped(body=N)` | the stated length runs past the parent, so the body was cut to `N` bytes; PS2204 |

The dump follows containers whatever the flags say, so a damaged file shows as much of its tree as the reader can walk. The depth limit and the record limit of `PptLimits` apply: when one is exceeded the tree ends with an `[error]` section.

### Example

The dump of a file with one user edit (`Current User`, `Pictures` and the property sets left out):

```
PptDump 1
file: minimal.ppt
format: Ppt
[streams]
root class={64818D10-4F9B-11CF-86EA-00AA00B929E8}
stream "PowerPoint Document" length=102 role=document
...
[user-edits]
start: 0x00000042 (offsetToCurrentEdit)
edit 0 offset=0x00000042
  header: RT_UserEditAtom type=0x0FF5 ver=0 inst=0 len=28
  offsetLastEdit: 0x00000000
  offsetPersistDirectory: 0x0000002E
  persist directory: offset=0x0000002E RT_PersistDirectoryAtom type=0x1772 ver=0 inst=0 len=12
    entry persistId=1 count=2
      1 -> 0x00000000
      2 -> 0x0000001C
count: 1
chain end: offsetLastEdit 0
[persist-directory]
1 -> 0x00000000 edit=0 record=RT_Document
2 -> 0x0000001C edit=0 record=RT_Slide
[records PowerPoint Document]
0x00000000 RT_Document type=0x03E8 ver=15 inst=0 len=20
  0x00000008 RT_DocumentAtom type=0x03E9 ver=1 inst=0 len=4
  0x00000014 RT_EndDocumentAtom type=0x03EA ver=0 inst=0 len=0
0x0000001C RT_Slide type=0x03EE ver=15 inst=0 len=10
  0x00000024 RT_SlideAtom type=0x03EF ver=2 inst=0 len=2
0x0000002E RT_PersistDirectoryAtom type=0x1772 ver=0 inst=0 len=12
0x00000042 RT_UserEditAtom type=0x0FF5 ver=0 inst=0 len=28
records: 7
[diagnostics]
none
```

(The full dump has every field of the user edit; lines were left out above.)

## Comparing dumps

A PPT to PPT round trip changes a file in documented ways only: it has one user edit, persist identifiers may be renumbered, and counts and hashes are recomputed (TR-PPT-002). A test dumps both files and compares the record trees section by section after applying those normalizations to the text; offsets in the tree change when a file is rewritten, so compare `type`, `ver`, `inst`, `len` and nesting, not the offsets.

## Tests

`tests/PowerSharp.Tests/Formats/Ppt/PptDumpSnapshotTests.cs` builds three presentations from literal bytes (one user edit; an incremental save with two user edits and a preserved storage; a damaged file without a `Current User` stream) and compares their dumps with the snapshots in `tests/PowerSharp.Tests/Formats/Ppt/Snapshots`. The corpus of real PPT files (S36) does not exist yet; when it does, add its files to the same test. A mismatch writes the dump it got to `Snapshots/<name>.actual.txt` beside the test assembly; review it and copy it over the snapshot when the change is intended.
