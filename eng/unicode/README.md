# Unicode Character Database input

This folder holds the pinned Unicode Character Database (UCD) files that `tools/UnicodeGen` reads to generate the Unicode tables of `PowerSharp.Text` and `PowerSharp.Primitives` (spec 12 section 6.3, FR-LYT-100). The input pipeline (T12.07.01), the table emitter and the MSBuild target `eng/Unicode.targets` (T12.07.02) belong to story S12.07.

```text
eng/unicode/
  versions.json      pinned versions: URL and SHA-256 of every file
  17.0.0/            the files of Unicode 17.0.0, flat, under their own names
  README.md          this file
```

## What is committed and why

The data files are committed. They are plain text, about 6.9 MB of generator inputs and 22.3 MB of conformance test inputs for Unicode 17.0 (29.2 MB in all), and published under the Unicode License v3, which allows redistribution (the license text is in `THIRD-PARTY-NOTICES.md`). Committing them keeps every clone buildable offline, lets the build target regenerate the tables without a network, and lets CI check that regeneration does not change the committed output. `.gitattributes` marks them `-text`, so line-end conversion can never change a hash. Besides the files that chapter 12 section 6.3 needs, the folder holds the official conformance test files that the test suites read (spec 12 section 1, spec 36 section 3; see "Conformance test inputs" below). They are catalogued as `UcdFormat.TestData`: `fetch` downloads them and `verify` and `parse` check their SHA-256 like every other file, but the generator never parses them.

## Commands

```bash
dotnet run tools/UnicodeGen/UnicodeGen.cs -- verify
dotnet run tools/UnicodeGen/UnicodeGen.cs -- parse
dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate
dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate --check
dotnet run tools/UnicodeGen/UnicodeGen.cs -- fetch
dotnet run tools/UnicodeGen/UnicodeGen.cs -- fetch --version 18.0.0 --pin --current
```

| Command | What it does |
|---|---|
| `verify` | Checks the SHA-256 of every file of the version against `versions.json` and that every file the tool needs is pinned. No parsing. |
| `parse` | Verifies, then parses every file into property maps (code point ranges to values), cross-checks them and prints the number of ranges and covered code points per property. Exit code 1 on a hash mismatch, a malformed line or an inconsistency. The hashes are verified on every run: a mismatch stops the run before anything is parsed. |
| `generate` | Parses like `parse`, packs the properties of chapter 12 section 6.3 into multi-stage tries (`TrieBuilder.cs`, `UnicodeTableGenerator.cs`) and writes them as C# sources to `src/PowerSharp.Text/Unicode/Generated/` (the full set) and `src/PowerSharp.Primitives/Unicode/Generated/` (the core subset), plus the test sample `tests/PowerSharp.Primitives.Tests/Unicode/CoreUnicodeSample.g.cs`. Unchanged files are not rewritten; stale `*.g.cs` files there are removed. Prints the table sizes and fails when they exceed NFR-LYT-011. The builds of `PowerSharp.Text` and `PowerSharp.Primitives` run it through `eng/Unicode.targets` when an input is newer than the generated files (opt out with `-p:PowerSharpGenerateUnicodeTables=false`; off when `CI=true`). |
| `generate --check` | Writes nothing; exit code 1 when the committed generated files differ from a regeneration. CI runs it. |
| `fetch` | Downloads the files that are missing or have the wrong hash and verifies each download against the pinned SHA-256. A download that does not match is rejected and the file on disk is left alone. Files that are present and match are not downloaded again (`--refresh` forces it). |
| `fetch --pin` | For a version or files that `versions.json` does not list yet: downloads them and records URL and SHA-256. Hashes that are already pinned are never rewritten. `--current` also makes the version the default. |

Options: `--version <v>` (default: `current` of `versions.json`), `--root <dir>`. The tool uses the network only for `fetch`, and only for `https://www.unicode.org/`; the manifest parser rejects other hosts. The tool is a repository tool, never library code.

## Files

| File | Source below `https://www.unicode.org/Public/<version>/` | Properties used |
|---|---|---|
| `UnicodeData.txt` | `ucd/` | General_Category, Canonical_Combining_Class, Bidi_Mirrored, canonical and compatibility decompositions, simple case mappings (including `<..., First>`/`<..., Last>` ranges) |
| `PropertyValueAliases.txt` | `ucd/` | short and long value names; all enumerated values are rewritten to the long names |
| `Blocks.txt` | `ucd/` | Block (font slot classification, spec 12 section 6.4.2; USE categories) |
| `Scripts.txt`, `ScriptExtensions.txt` | `ucd/` | Script, Script_Extensions (short codes; the `<script>` default means "the Script value") |
| `LineBreak.txt` | `ucd/` | Line_Break |
| `EastAsianWidth.txt` | `ucd/` | East_Asian_Width |
| `GraphemeBreakProperty.txt`, `WordBreakProperty.txt` | `ucd/auxiliary/` | Grapheme_Cluster_Break, Word_Break |
| `DerivedBidiClass.txt` | `ucd/extracted/` | Bidi_Class including the defaults of unassigned code points |
| `DerivedJoiningType.txt`, `DerivedJoiningGroup.txt` | `ucd/extracted/` | Joining_Type, Joining_Group |
| `VerticalOrientation.txt` | `ucd/` | Vertical_Orientation |
| `HangulSyllableType.txt` | `ucd/` | Hangul_Syllable_Type |
| `IndicSyllabicCategory.txt`, `IndicPositionalCategory.txt` | `ucd/` | Indic_Syllabic_Category, Indic_Positional_Category (USE categories) |
| `PropList.txt` | `ucd/` | Regional_Indicator and the other binary properties |
| `DerivedCoreProperties.txt` | `ucd/` | Default_Ignorable_Code_Point, Indic_Conjunct_Break (`InCB`), and the other derived core properties |
| `DerivedNormalizationProps.txt` | `ucd/` | Full_Composition_Exclusion and the normalization quick-check properties |
| `emoji-data.txt` | `ucd/emoji/` | Emoji, Emoji_Presentation, Emoji_Modifier, Emoji_Modifier_Base, Emoji_Component, Extended_Pictographic |
| `BidiMirroring.txt`, `BidiBrackets.txt` | `ucd/` | Bidi_Mirroring_Glyph, Bidi_Paired_Bracket, Bidi_Paired_Bracket_Type |
| `SpecialCasing.txt` | `ucd/` | full and conditional case mappings |
| `emoji-zwj-sequences.txt` | `emoji/` | the emoji ZWJ sequence list |

The list lives in `UcdCatalog` in `tools/UnicodeGen/UcdManifest.cs`.

## Conformance test inputs

These files are inputs of the test projects, not of the generator. They are pinned in `versions.json`, verified by `verify` and `parse`, and ignored by the table generator (format `TestData`). Each header names Unicode 17.0.0 (`emoji-test.txt` says `Version: 17.0`); `CommittedTestDataFiles_NameUnicode17InTheirHeader` checks that.

| File | Source below `https://www.unicode.org/Public/<version>/` | Used by |
|---|---|---|
| `BidiTest.txt`, `BidiCharacterTest.txt` | `ucd/` | UAX #9 conformance (FR-LYT-104) |
| `NormalizationTest.txt` | `ucd/` | UAX #15 conformance, all four forms (FR-LYT-112, FR-LYT-117) |
| `CaseFolding.txt` | `ucd/` | case folding data for tests (not a generator input; the generator reads `SpecialCasing.txt` and `UnicodeData.txt`) |
| `LineBreakTest.txt` | `ucd/auxiliary/` | UAX #14 conformance (FR-LYT-106) |
| `GraphemeBreakTest.txt`, `WordBreakTest.txt`, `SentenceBreakTest.txt` | `ucd/auxiliary/` | UAX #29 conformance (FR-LYT-109) |
| `SentenceBreakProperty.txt` | `ucd/auxiliary/` | Sentence_Break property data for the `SentenceBreakTest.txt` suite |
| `emoji-test.txt` | `emoji/` | UTS #51 recognition of every fully-qualified sequence (FR-LYT-111) |

They live flat next to the generator inputs. A conformance file that a new Unicode version renames or moves is handled like any other catalog change (step 1 of "Adopting a new Unicode version"), and step 2 of that list fetches the new conformance files together with the data files.

## Parsing rules

- The common format is `code point(s) ; value # comment`. Multi-property files use `code point(s) ; Property [; value]`; a line without a value is a binary property and its code points get the value `Yes`.
- `# @missing: range ; value` lines are defaults for the code points that no data line assigns. Later `@missing` lines win over earlier ones (DerivedBidiClass.txt lists a global default and then per-block defaults); data lines win over all of them.
- Data lines and `@missing` lines of one file spell values differently (`BN` and `Left_To_Right`). After parsing, every enumerated property is rewritten to the long value names of `PropertyValueAliases.txt`, so a property map never mixes spellings. A value that `PropertyValueAliases.txt` does not know is an error.
- Parsing is strict: a malformed line, a wrong field count, an overlapping line, a decreasing code point in `UnicodeData.txt` or a `First` line without its `Last` line fails the run and names the file and the line. Nothing is skipped silently.
- Parsing does not depend on the machine culture and the result does not depend on the order of the lines of a file.
- `THIRD-PARTY-NOTICES.md` names the copyright years of the Unicode data. `parse` compares the last year with the `© YYYY Unicode, Inc.` header of the files and fails when they differ.

## Adopting a new Unicode version

Unicode publishes a new version every September. Steps (FR-LYT-115, ADR-0008):

1. Read the release notes and the UAX #44 changes. Look for renamed or new data files, new properties or property values and changes to the `@missing` format. If the file set changed, adjust `UcdCatalog` in `tools/UnicodeGen/UcdManifest.cs` and the table above.
2. Fetch and pin the new version: `dotnet run tools/UnicodeGen/UnicodeGen.cs -- fetch --version <new> --pin --current`. This writes `eng/unicode/<new>/` and adds the URLs and SHA-256 values to `versions.json`. Review the diff of `versions.json`: only the new version appears, the old version's hashes do not change.
3. Run `parse`. Fix what it reports: new property values that the parsers or `PropertyValueAliases.txt` handling reject, or an inconsistency between files. Update `THIRD-PARTY-NOTICES.md` when the notice reports a new copyright year.
4. regenerate the tables (`generate`, or build `PowerSharp.Text` or `PowerSharp.Primitives`, whose MSBuild target runs it) and commit the regenerated output with the data. New property values change the generated `Ucd*` enums; fix the code that uses them.
5. The conformance files of the new version (the table "Conformance test inputs") were fetched and pinned by step 2; check that each header names the new version and rerun the conformance suites; every one must pass 100 % (TR-LYT-003). Adjust algorithms where UAX #9, #14, #15, #29 or UTS #51 changed.
6. Update the standards index `docs/standards/README.md` (Unicode, UAX and UTS revisions) and the version named in spec 12, spec 36 and ADR-0008 where they say "17.0".
7. Remove the folder of the old version when no test or decision needs it, and drop it from `versions.json` in the same change.
8. Run `dotnet test PowerSharp.slnx`, in particular `UnicodeGen*Tests` in `tests/PowerSharp.Tools.Tests`, and check that CI's regeneration check is clean.

Hashes are never edited by hand. To change a pinned file, pin a new version (or ask the owner to approve a `fetch --refresh` after a Unicode errata republication) and explain the reason in the commit message.

## What the generator writes

| Output | Content | Size (Unicode 17.0.0) |
|---|---|---|
| `src/PowerSharp.Text/Unicode/Generated/` | The full set of chapter 12 section 6.3 as internal `UnicodeTables` (typed lookups per property) and internal `Ucd*` enums; 11 tries, the mapping tables and the emoji ZWJ list. `UnicodeData` in `src/PowerSharp.Text/Unicode/UnicodeData.cs` is the checked façade (T12.07.04). | 357,111 bytes of 614,400 (NFR-LYT-011) |
| `src/PowerSharp.Primitives/Unicode/Generated/CoreUnicodeData.g.cs` | The core subset: General_Category, Script, East_Asian_Width, Default_Ignorable_Code_Point and the derived font slot class, with the public enums `UnicodeGeneralCategory`, `UnicodeScript` and `UnicodeEastAsianWidth`. `CoreUnicode` (T12.07.03) wraps it. | 57,696 bytes of 81,920 |
| `tests/PowerSharp.Primitives.Tests/Unicode/CoreUnicodeSample.g.cs` | The expected values of 1,000 code points that a seeded generator (`CoreSampleSeed`) picks, read from the parsed UCD and not from the tries. `CoreUnicodeTests` compares the compiled lookups with it. | about 76 KB of test data |

Derived values, none of which a UCD file lists:

- **Decomposition_Type** is read from the `<tag>` of a `UnicodeData.txt` decomposition (canonical when there is none).
- **Font slot class** (chapter 12 section 6.4.2, rules 2 to 4) is Latin, East Asian, complex script or neutral: the scripts of rules 2 and 3 by name, the Common characters of the twelve CJK blocks of rule 2 by Block, every other script Latin, Common, Inherited and Unknown neutral. The rules that need the run (1, 5 and 6) are in `CoreUnicode.ClassifyFontSlots`.
- **USE category** (`DeriveUseCategory` in `UnicodeTableGenerator.cs`) follows the tables of Microsoft's script development specification for the Universal Shaping Engine (the page "Universal Shaping Engine", Typography documentation), reading Indic_Syllabic_Category, Indic_Positional_Category, General_Category, Joining_Type, Script and a few named code points. Two gaps: the hieroglyph classes of the specification need `IndicSyllabicCategory-Additional.txt`, which is not a pinned UCD file, so the hieroglyph controls fall to Other; and Consonant_Initial_Postfixed, which the specification does not list, is treated as a consonant (Base). Chapter 12 section 6.3 does not define the derivation. The Universal Shaping Engine closes the first gap (T12.08.06): `tools/UnicodeGen/UseCategoriesGen.cs` applies the specification's override files of `eng/opentype/use/`, hieroglyph classes included, and gives the classes without a position one; it writes the characters whose class differs from this trie to `src/PowerSharp.Text/Shaping/Shapers/Use/UseCategories.g.cs`, and the shaper reads the trie for the rest.
- **Full case mappings** take the unconditional lines of `SpecialCasing.txt` over the simple mappings of `UnicodeData.txt`; the conditional lines (language and context) are a separate table. **Cased**, **Case_Ignorable** and **Soft_Dotted** are stored because the conditions of `SpecialCasing.txt` need them.

To change the sample (more code points, another seed), edit `CoreSampleSize` or `CoreSampleSeed` in `tools/UnicodeGen/UnicodeTableGenerator.cs` and run `generate`; `TrieBuilderTests` fails when the committed sample differs from a regeneration.
