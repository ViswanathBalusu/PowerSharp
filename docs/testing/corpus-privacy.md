# Corpus privacy and license workflow

This page is the workflow for contributors who add a file to the test corpus and for the maintainers who review it. It covers the privacy scan and the review record (T36.02.07, FR-TST-073, FR-TST-074) and the license checks and notices that run next to it (T36.02.06, FR-TST-070 to FR-TST-072, FR-TST-075, FR-TST-076). The corpus layout, the manifest and the other `powersharp-corpus` commands are in [spec 36](../spec/36-testing-conformance.md) sections 4 and 6; the tool is in `tools/corpus`.

Run the tool from the repository root:

```bash
dotnet run --project tools/corpus -c Release -- <command>
```

Nothing in this workflow reads from or writes to the network except `fetch`, `add` and the store they use (spec 36 section 4.2). The privacy scan and the license checks read local files only.

## Contributors

1. **Check the file yourself first.** Open it in the application that made it. Remove names, e-mail addresses, phone numbers, comments, speaker notes with personal content, hidden slides and embedded images that show people or documents. A file with real personal data is not added, even when the scan would only warn.
2. **Scan it before adding it.** `privacy-scan` accepts a file or a directory (it skips `.git` and `Aspose.Slides`, and never follows links):

   ```bash
   dotnet run --project tools/corpus -c Release -- privacy-scan path/to/deck.pptx
   ```

   The output is one line per finding, `file: warning|error PRVnnn: location: message`, then a summary line. Findings never contain the value itself: names, addresses and numbers are masked (`J*** D**`, `j***@***.com`, `+** ** *****67`), so the output is safe to paste in a pull request. The exit code is 1 only when a file is rejected (see below).
3. **Add it** with the options that spec 36 section 6.6 lists. `add` runs the license check and the privacy scan itself and prints the findings after its summary line:

   ```bash
   dotnet run --project tools/corpus -c Release -- add path/to/deck.pptx --group public-web --license CC-BY-4.0 --source https://example.com/deck.pptx --attribution "Deck by A. Author" --redistributable
   ```

   The new entry has `privacyReview: { reviewer: null, date: null }`. It is pending, and a pending entry may not be in any subset.
4. **Fix or explain every finding.** If a finding is a real personal datum, remove it from the file and add the cleaned file instead. If it is harmless (a public project e-mail address, the name of the team's own tool account, a sample phone number such as 555-0100), say so in the pull request description. Findings that come from the file's own structure (thumbnail, custom XML, embedded objects) need a look at that part of the file.
5. **Open the pull request** with the manifest change. A maintainer records the review (next section) in the same pull request or in a follow-up commit.

### Files that are rejected

A file produced by Aspose software is never added (ADR-0006, FR-TST-074). The scan rejects it when the producer string of the file names Aspose (`Application` in `docProps/app.xml`, `meta:generator` in ODF, the application name in a binary PPT), when a text or a link in the file mentions Aspose (evaluation watermarks, links to Aspose sites) and when `--producer` names it. `add` prints the error, writes nothing and uploads nothing. `privacy-review` never accepts such a file, `--accept` does not change that, and `privacy-check` fails while an active entry has such a producer. Retire the entry (`retire <id> --reason ...`) if it is already in the corpus.

The tool never opens anything below an `Aspose.Slides` directory.

## Maintainers: recording the review

A maintainer looks at the file and its findings, then records the review. The command reads the verified file from the local cache, so run `fetch` first (the cache is `corpus/.cache`, never committed):

```bash
dotnet run --project tools/corpus -c Release -- fetch
dotnet run --project tools/corpus -c Release -- privacy-review <group>/<name> --reviewer "<your name>" --accept
```

- `--reviewer` is required. The date is today's date in UTC, taken from the clock of the tool; it cannot be set by hand, and neither can the reviewer be left empty.
- Without findings the command records the review without `--accept`. With findings it prints them and stops (`PRV035`) until `--accept` says that you looked at each one and found it harmless, or that the person concerned agreed.
- The command refuses when the id is unknown (`PRV031`), the entry is retired (`PRV032`), the file is not in the cache (`PRV033`), the cached file does not match the hash of the entry (`PRV034`) or the entry was reviewed already (`PRV036`). In all these cases the manifest stays as it was.
- The review is a record in the manifest, `privacyReview: { reviewer, date }`. To redo a review (for example after the file was replaced) retire the entry and add the new file under a new id.

### The subset gate

`privacy-check` reads every subset in `corpus/subsets/*.txt` and fails (`PRV040`) when a subset lists an entry whose review is pending. Run it in CI next to `validate`. An entry that no subset lists may stay pending: the file is stored but no test selects it. Subsets list only reviewed entries.

```bash
dotnet run --project tools/corpus -c Release -- privacy-check
```

## What the scan looks at

| Code | What | Where |
|---|---|---|
| PRV001 | e-mail address | text of slides, notes, comments, `mailto:` links, ODF content, binary PPT text |
| PRV002 | phone number (international, bracketed area code, 3-3-4 groups, national numbers starting with 0, `tel:` links) | the same places |
| PRV003 | author name | `dc:creator` in `docProps/core.xml`, `meta:initial-creator`, the author in the binary summary information |
| PRV004 | last modified by | `cp:lastModifiedBy`, `dc:creator` of ODF meta, the binary summary information, `Current User` |
| PRV005 | comment author (name, initials, user id) | `ppt/commentAuthors.xml`, `ppt/authors.xml`, ODF annotations, binary PPT comments |
| PRV006 | company or manager | `docProps/app.xml`, the document summary information |
| PRV007 | custom properties | `docProps/custom.xml`, `meta:user-defined`, user-defined properties of the binary format |
| PRV008 | local file path or link to a local file | text and external relationships (`C:\...`, `\\server\...`, `file:///...`, `/Users/...`, `/home/...`) |
| PRV009 | thumbnail | `docProps/thumbnail.*`, `Thumbnails/*` |
| PRV010 | macros, embedded objects, custom XML parts | the file as a whole, `customXml/*` |
| PRV020 | producer names Aspose software (rejects) | the producer fields above |
| PRV021 | text or link mentions Aspose (rejects) | text and links |
| PRV050 | encrypted file; its content cannot be scanned | the file as a whole |
| PRV090 | part that could not be read (broken XML, limits reached, DTD that is not allowed) | the part, or the file |
| PRV099 | more than 25 findings of one code; the rest is counted, not listed | the file |

Findings are sorted by code, then location, then message, and repeated findings are listed once, so the output is the same on every run and on every machine.

The scanner uses `System.IO.Compression`, `System.Xml` and the CFB reader of the feature scanner. It sets the same limits as the feature scanner (`ScanLimits`) and does not resolve DTDs or external entities. It does not open embedded objects, macros or images: the findings PRV009 and PRV010 tell the reviewer to look at them.

### Heuristics and false positives

The matching prefers a false alarm to a miss. Expect these:

- **Phone numbers.** A run of digits with separators is reported when it has the shape of a phone number. Version strings (`16.0.17928.20114`), dates, plain digit runs without separators and prices are not reported, but a part number written as `555-123-4567` is.
- **E-mail addresses.** Strings such as `icon@2x.png` are recognised as file names and skipped. Addresses at `example.com`, `example.org` and `example.net` are still reported: use them in a pull request description as an explanation, not as a reason to skip the review.
- **Names.** The scanner does not guess names in slide text. Only the structured fields above are names, so a name typed into a slide, a note or an image is for the reviewer to find.
- **Binary PPT.** Text in `PowerPoint Document` is scanned record by record (text characters, text bytes and comment strings); other records are not read.

If the scan reports something wrong or misses something, change the scanner and its tests (`tests/PowerSharp.Tools.Tests/Corpus/PrivacyScanTests.cs`) in the same pull request.

## Licenses

`add` checks the license before it writes anything. The same rules run over the whole corpus with:

```bash
dotnet run --project tools/corpus -c Release -- check-licenses
```

| Code | Rule |
|---|---|
| LIC001 | `--license` is an SPDX license expression: ids joined by `AND`, `OR` and `WITH`, parentheses, `+` after an id, `LicenseRef-permission-<n>`; operators in upper case; at most 200 characters |
| LIC002, LIC007 | every license id and exception id is in the pinned list `eng/spdx-licenses.json` |
| LIC003, LIC004 | the only `LicenseRef` allowed is `LicenseRef-permission-<n>`, and `<n>` must be recorded in `corpus/permissions.json` |
| LIC005 | a file the team authored (`--source team`) is licensed MIT or CC0-1.0 (FR-TST-075) |
| LIC006 | `--redistributable` is only for a license that allows redistribution (FR-TST-071); the non-commercial and no-derivatives families and permissions recorded as not redistributable do not |
| LIC008 | warning: a deprecated SPDX id; the message names the replacement |
| LIC010, LIC011 | a team file made with PowerPoint or LibreOffice records the tool version (`--producer-version`) and the purpose (`--notes`), and, as a warning, the author (`--attribution`) (FR-TST-075) |
| LIC020 | warning: a redistributed file under a license that requires attribution has attribution `none` |
| LIC030 | `check-licenses`: a file whose license is not embeddable lacks the tag `license:non-embeddable` |
| LIC050 | `corpus/permissions.json` is not valid |

**Embedding.** A file under a copyleft license (weak, strong or network, including share-alike Creative Commons licenses), under a restricted one (non-commercial, no derivatives) or under a written permission is used for testing only and never embedded in a package, a sample or documentation (FR-TST-072). `add` gives such an entry the manual tag `license:non-embeddable` and says so. For `A OR B` the file is embeddable when one alternative is, for `A AND B` only when both are.

**Written permissions.** A file that is used with the owner's written permission has the license `LicenseRef-permission-<n>`. The permission is a record in `corpus/permissions.json`:

```json
{
  "permissions": [
    {
      "id": "LicenseRef-permission-1",
      "grantor": "Example Corp.",
      "date": "2026-02-03",
      "scope": "Test decks for PowerSharp",
      "redistributable": false
    }
  ]
}
```

A permission is recorded in the pull request that first uses it, with the grantor, the date and what it covers; the written permission itself is kept by the maintainers, not in the repository. A file under a permission is never embeddable.

**The pinned SPDX list.** `eng/spdx-licenses.json` is a subset of the SPDX license list: the ids that the spec and the corpus policy name and the common ones. It records the list version it mirrors, the category of each license (permissive, public domain, weak copyleft, strong copyleft, network copyleft, restricted), whether the license needs attribution and the replacement of deprecated ids. The tool embeds it and never downloads anything. To add or refresh ids, take them from the official `spdx/license-list-data` release by hand, keep the file sorted by id in ordinal order, update the version, and run the licensing tests; the update procedure is also written in the file.

## Notices

`THIRD-PARTY-NOTICES.md` in the repository root holds the notices for files that the repository redistributes. The corpus part is generated between the markers `<!-- corpus-notices:begin ... -->` and `<!-- corpus-notices:end -->`; the rest of the file is written by hand and is not touched:

```bash
dotnet run --project tools/corpus -c Release -- notices
dotnet run --project tools/corpus -c Release -- notices --check
```

The block lists every active entry that is marked redistributable and whose license requires attribution, sorted by id, with the license, the source and the attribution text. Entries that are not redistributed, retired entries and licenses without an attribution duty (CC0-1.0, the Unlicense) are not listed. The output is deterministic and keeps the line endings of the file. `--check` writes nothing and fails (`NOT001`) when the block is out of date, so CI can require the generated notices to be committed. A damaged marker pair is reported (`NOT002`) and nothing is written. The command refuses to run while a license rule fails.
