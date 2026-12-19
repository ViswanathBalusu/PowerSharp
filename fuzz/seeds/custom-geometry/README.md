# custom-geometry seeds

Text seeds for the target `custom-geometry` (T09.17.04, TR-SHP-011, FR-SHP-303, FR-SHP-308): the content of `p:spPr` after the transform, here one `a:custGeom`.

Source: the 186 preset shape definitions of ECMA-376 Part 1, 5th edition, `eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml`, each written as an `a:custGeom` (adjust values, guides, handles, connection sites, text rectangle, paths, in schema order). The command below ran the 186 candidates, set aside the three that are longer than 4,096 bytes, and distilled the rest to the smallest input of each behaviour signature, so the seven files here stand for the presets. No `.pptx` file and no presentation content.

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- seeds custom-geometry --from <folder of the candidates>
```
