# ECMA-376 preset geometry definitions

This folder holds the two electronic attachments of ECMA-376 Part 1 that `tools/GeometryGen` compiles into the preset geometry tables of `PowerSharp` (spec 09 FR-SHP-080, FR-SHP-081, FR-SHP-150, T09.03.01):

```text
eng/ecma376/
  versions.json                     edition, source URL and SHA-256 of the archive, the attachment archive and both files
  part1-5th-2016/
    presetShapeDefinitions.xml      the 187 preset shapes of ST_ShapeType (ECMA-376 Part 1 section 20.1.10.56)
    presetTextWarpDefinitions.xml   the preset text warps of ST_TextShapeType (section 20.1.10.76)
  README.md                         this file
```

## Source

| Item | Value |
|---|---|
| Standard | ECMA-376 Part 1, Fundamentals and Markup Language Reference, 5th edition, December 2016 (`ECMA-376-1:2016`), the newest edition of Part 1 ([ADR-0008](../../docs/spec/adr/0008-latest-standards-policy.md)) |
| Publisher page | https://ecma-international.org/publications-and-standards/standards/ecma-376/ |
| Archive | https://ecma-international.org/wp-content/uploads/ECMA-376-1_5th_edition_december_2016.zip, 43,501,721 bytes, SHA-256 `9d0bcad9cf06054785b03762fcfadbf6bab7e54a5f9d69434e34b7fd464d4129` |
| Attachment archive inside it | `OfficeOpenXML-DrawingMLGeometries.zip`, SHA-256 `a8517838a3a60492d267d1ff92e1ebd831adc04584de79a38a5532a68902abf6` |
| `presetShapeDefinitions.xml` | 559,368 bytes, SHA-256 `2f7c868d857c1e3c4b5a6068759fe0e07d77ad58377a6618d1b02ba3507b6939` |
| `presetTextWarpDefinitions.xml` | 51,599 bytes, SHA-256 `89640bd4aeedfa2c578d1d1acc50d569865ebdef315fd4b468087c25e36acada` |
| Downloaded | 2026-12-11, from ecma-international.org only |

The files are committed unchanged (UTF-8 with a byte order mark and CRLF line ends for the shape file). `.gitattributes` marks them `-text`, so line-end conversion can never change a hash. The archives are read as data: nothing in them is run.

## License

Copyright © Ecma International. The attachments carry no notice of their own; the Ecma International default copyright notice applies, which permits copying and distribution of the unmodified files and derivative works that implement the specification in conforming products (its item iv). The notice is reproduced in full in [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md) (spec 09 FR-SHP-091, decision D-029).

## Commands

```bash
dotnet run tools/GeometryGen/GeometryGen.cs -- verify
dotnet run tools/GeometryGen/GeometryGen.cs -- generate
dotnet run tools/GeometryGen/GeometryGen.cs -- generate --check
dotnet run tools/GeometryGen/GeometryGen.cs -- fetch
dotnet run tools/GeometryGen/GeometryGen.cs -- eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml eng/ecma376/part1-5th-2016/presetTextWarpDefinitions.xml
```

| Command | What it does |
|---|---|
| `verify` | Checks the SHA-256 of both files against `versions.json`. |
| `generate` | Verifies, then writes `src/PowerSharp/Shapes/Geometry/Generated/PresetShapeTable.g.cs` and `PresetTextWarpTable.g.cs`. `--check` writes nothing and exits 1 when a committed file differs from a regeneration (CI). |
| `fetch` | Downloads the archive from the URL in `versions.json` (ecma-international.org only), checks the SHA-256 of the archive, of the attachment archive and of both files, and writes the files. |
| two file paths | Generates from the given files; with the pinned files the output is byte-identical to `generate`. `--partial` accepts a file that defines only some tokens (samples and tests). |

Exit codes: 0 success, 1 check mismatch or verification failure, 2 usage or input error.

## Errata

Every edition of `presetShapeDefinitions.xml` that Ecma publishes (1st to 5th were compared) has the same gaps, which the generator handles explicitly (`GeometryVocabulary` in `tools/GeometryGen/GeometryDefinitions.cs`); a full generation fails when an erratum no longer matches the input, so a new edition is reviewed:

| Erratum | Handling |
|---|---|
| `upDownArrow` is defined twice (identically) and `upArrow` not at all | The duplicate is dropped. `upArrow` is a team-authored definition, the vertical mirror image of `downArrow` (`GeometryVocabulary.Supplement`). |
| `xB`, `yB` of `circularArrow`, `leftCircularArrow`, `leftRightCircularArrow` and `xJ`, `yJ` of `leftRightCircularArrow` are written `+- xH 0 dxB 0` (four operands) | Read with the first three operands; the extra operand is a literal 0. |
| `curvedLeftArrow` uses the undefined name `cd3` as a connection-site angle | Read as `cd2`, the mirror image of the matching site of `curvedRightArrow`. |
| `rtTriangle` uses `wd12`; `flowChartManualInput` and `flowChartPunchedTape` use `hd10` | Built-in guides w/12 and h/10, by the naming pattern of `wd10` and `hd8`; neither is in spec 09 section 6.6 or the list of ECMA-376 Part 1 section 20.1.10.56. |
| `presetTextWarpDefinitions.xml` has no `textNoShape` | `textNoShape` is the absence of a warp; its definition is empty. |

## Updating to a new edition

1. Point `archive` in `versions.json` to the new Part 1 archive on ecma-international.org, put the new archive and file hashes in, set `directory` to a new folder name and update `edition`.
2. Run `fetch`, then `generate`. Review every erratum the generator reports as no longer needed, and the diff of the generated tables.
3. Update the edition in `THIRD-PARTY-NOTICES.md`, this file and `docs/standards/README.md`, and delete the old folder.
