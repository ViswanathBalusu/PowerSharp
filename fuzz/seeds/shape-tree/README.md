# shape-tree seeds

Text seeds for the target `shape-tree` (T09.17.05, TR-SHP-011): a whole `p:spTree` element.

Source: 348 candidates built from the 186 preset shape definitions of ECMA-376 Part 1, 5th edition, `eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml`: one shape per preset with its own adjust values, twelve presets at a time in two nested groups with every third ID repeated on purpose, and one freeform per preset that is short enough. The command below distilled them to the smallest input of each behaviour signature (the signature of this target is its outcome and number of shapes), which leaves the two files here; the built-in seeds of the target cover the structures that the presets do not (AlternateContent, depth, tables, connectors). No `.pptx` file and no presentation content.

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- seeds shape-tree --from <folder of the candidates>
```
