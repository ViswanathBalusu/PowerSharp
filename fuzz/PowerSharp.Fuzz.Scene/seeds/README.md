# Seeds of the `scene-build` target

The target ([`SceneBuildFuzzTarget.cs`](../SceneBuildFuzzTarget.cs), T24.28.01, TR-SCN-018) loads a presentation package and builds its slides, layouts, masters and a shape picture for each slide.

No seed files are stored here. The seeds come from:

- `PptxSeedPackages`, the built-in packages of the `pptx-reader` target;
- [`SceneSeedPackages.cs`](../SceneSeedPackages.cs), decks of one slide with the features of the scene fixture decks (fills, lines, custom geometry, groups, effects, 3D, text, a table, pictures). The fixture decks themselves are longer than the 4,096 bytes that the engine keeps.

To start from the minimized corpus of the reader too:

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- campaign --target scene-build --corpus artifacts/scene-corpus --seconds 300
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- seeds scene-build --from fuzz/seeds/pptx-reader --from artifacts/scene-corpus/scene-build --out artifacts/scene-seeds
```

A fixed finding becomes a regression input in `fuzz/regressions/scene-build/` ([README](../../regressions/README.md)).
