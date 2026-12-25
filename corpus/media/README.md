# Media corpus

The decks that audio, video, captions, 3D models, camera feeds and recordings are checked against (TR-MED-001, TR-MED-002, TR-MED-008). No deck is kept in git ([corpus.md](../../docs/testing/corpus.md)).

`manifest.json` has three lists:

| List | What |
|---|---|
| `files` | each deck with its license and the program that made it. A deck of the corpus store has its hash; `generated/...` is built by `tests/PowerSharp.Conformance/Corpora/MediaDecks.cs` when the tests run and is never stored |
| `cases` | each case and up to two files that hold it, those of the store first |
| `missing` | cases that no file holds, and why |

A case is an element (`p14:trim@st`), or a named one. `container:...` is a container of spec 15 section 6.1. Its sample is built field by field from the public layout of the format and holds headers and silence, so no license of others applies.

The lists are read from the markup without the library (`tests/PowerSharp.Conformance/Corpora/MarkupTokens.cs`, `tests/PowerSharp.Conformance/Corpora/FeatureCorpus.cs`). To write them again after a deck or a case has changed:

```bash
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test --project tests/PowerSharp.Conformance -c Release --filter "FullyQualifiedName~MediaCorpusManifestTests"
```

`MediaObjectRoundTripTests` and `MediaObjectSchemaTests` run over the files. OLE objects, controls, legacy diagrams, zooms and ink have the same lists in `corpus/objects/manifest.json`, built by `MediaObjectDecks.cs`.

The subfolders say what is still wanted from newer versions of PowerPoint.
