# Animation corpus

The decks that PowerSharp's timings and transitions are checked against (TR-ANI-001, spec 20 section 9). PowerPoint made all of them from the scripts in the folders below; the decks themselves are in the corpus store, not in git ([corpus.md](../../docs/testing/corpus.md)).

| Path | What |
|---|---|
| `manifest.json` | the files, with their hash, script, author, license and program, and the features that each one exercises |
| `presets/` | each entry of the preset gallery with its options, builds, and edits of effects |
| `timing/` | triggers, repeats, sounds, playback of media, chart and diagram builds |
| `structure/` | the shapes of the timing tree |
| `edits/` | what editing shapes does to their effects |
| `transitions/` | each transition with its options |

## Features

The list of a file is not written by hand. `tests/PowerSharp.Conformance/Animation/AnimationCorpus.cs` reads it from the markup without the library, and `CorpusManifestTests` compares it. To write the lists again after a deck has changed:

```powershell
$env:POWERSHARP_UPDATE_SNAPSHOTS = '1'
dotnet test --project tests/PowerSharp.Conformance -c Release --filter "FullyQualifiedName~CorpusManifestTests"
```

`missing` says what no file exercises, and why. An entry must go when a file exercises it.

## A new deck

1. Add its script to a folder above, and make the deck in PowerPoint with the personal information removed.
2. Add the deck to the corpus with a tag `feature:fixture-animations`, `feature:fixture-animation-presets` or `feature:fixture-transitions`.
3. Add its entry to `manifest.json` with `"features": []`, sorted by `id`, and write the lists as above.