# Corpus subsets

A subset is a named list of corpus ids with fixed membership (FR-TST-048). Harnesses ask for a subset by name (`Corpus.Subset("m1-roundtrip")`) or select files with a tag query (`Corpus.Query("format:pptx and feature:table and not malformed")`, FR-TST-043); they never list files themselves. Because the membership is committed here, results of two runs are comparable: the same name means the same files until a pull request changes the list.

The files live in `corpus/subsets/<name>.txt`. The corpus data itself is not in git: `corpus/manifest/<group>.json` describes each file and the content is fetched by SHA-256 into `corpus/.cache/` (spec 36 section 3.3).

## Naming

A subset name is lower-case letters and digits separated by single hyphens, and the file is `<name>.txt`: `m0-smoke`, `m1-roundtrip`, `m2-visual`, `m3-pdf`. The convention is `<milestone>-<purpose>`; a purpose that serves several harnesses gets a name that says so rather than the name of one harness. The loader rejects any other name before it touches the file system, so a name can never point outside this folder.

## Format

UTF-8 text, one corpus id per line.

```text
# m1-roundtrip: files every M1 round-trip run covers.
team-authored/blank-16x9
team-authored/title-and-content

m365/zoom-slide   # trailing comments are allowed
```

- An id is `<source-group>/<name>`, exactly as in the manifests.
- `#` starts a comment that runs to the end of the line. Blank lines are ignored.
- Keep the ids sorted in ordinal order (`LC_ALL=C sort`), one per line, so that a change shows up as added and removed lines in review. The loader does not depend on the order: it returns the files in ordinal order of the id.
- The loader fails the test (with the file name and line) for an id that is not an active entry of any manifest, for a retired entry, for an id listed twice, and for a file whose privacy review is still pending. A subset that names such a file would silently shrink or leak, so it is an error and not a warning.

## What belongs in a subset

- Only files that are redistributable and have a recorded privacy review (SR-TST-002, spec 36 section 6.6). A pending review keeps the file out of every subset.
- Malformed and hostile files (the `malformed` and `hostile` source groups, FR-TST-047) stay out of the round-trip and visual subsets. A test that needs them selects them explicitly by tag query or through a subset made for that purpose (for example a robustness subset).
- A subset serves one harness purpose at one milestone. Round-trip, schema and determinism checks of the fast per-PR run use small subsets; the nightly run uses larger ones. Keep the per-PR subsets small enough for the 10-minute budget of NFR-TST-001 and for the fetch budget of NFR-TST-007.

## Adding or changing a subset

1. Make sure the files are in the manifests as active entries with a completed privacy review (`powersharp-corpus add`, spec 36 section 6.6). Run `dotnet run --project tools/corpus -c Release -- validate`.
2. Create or edit `corpus/subsets/<name>.txt` and keep it sorted.
3. Run the harness that uses the subset. `dotnet run --project tools/corpus -c Release -- fetch` fills the cache; a test that reads a file that is not in the cache is reported as inconclusive with this command.
4. Open a pull request that changes only the subset and, when needed, the manifests. Say in the description why members were added or removed: result history is compared run over run, and a changed membership explains a changed result.

Do not retire an entry that a subset lists without removing it from the subset in the same change (FR-TST-050).

## Reading subsets in tests

`Corpus.Subset(name)` returns `CorpusFile` objects: `Id`, `Sha256`, `Format`, `Tags` and `OpenRead()`, which opens the file from the cache and verifies its size and SHA-256 on the first read. A file that is not in the cache marks the test inconclusive with the fetch command; a file with a wrong hash fails the test. Tests never use the network. `Corpus.Open(root)` reads a corpus below another directory, which is how the utilities test the loader on a fixture. The code is in `tests/PowerSharp.TestUtilities/Corpus/`.
