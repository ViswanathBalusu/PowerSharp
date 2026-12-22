# SmartArt position decks

The decks are in the corpus store, not in git. `corpus/manifest/team-authored.json` lists them; fetch them with `dotnet run --project tools/corpus -c Release -- fetch`.

| Entry | Offset of the frame (EMU) |
|---|---|
| `smartart-position-1` | 0, 0 |
| `smartart-position-2` | 1,524,000, 1,397,000 |
| `smartart-position-3` | 6,096,000, 2,794,000 |
| `smartart-position-4` | -3,048,000, 4,826,000 |

All four show the same diagram of three nodes in a frame of the same size. Its data, layout, colors and quick style were written by hand from ECMA-376 part 1 clause 21.4; PowerPoint 16.0 build 20625 laid it out and wrote the drawing part. `New-SmartArtPositions.ps1` makes them again: it takes the PowerPoint application object and an output directory.

`tests/PowerSharp.Conformance/SmartArt/DrawingCoordinateTests.cs` shows with them that drawing coordinates are relative to the frame ([engine notes](../../../docs/smartart/engine-notes.md)).
