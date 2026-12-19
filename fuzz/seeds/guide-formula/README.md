# guide-formula seeds

Text seeds for the target `guide-formula` (T09.17.04, TR-SHP-011, FR-SHP-308): one guide to a line, `@name formula` for an adjust value and `name formula` for a guide.

Source: the adjust values and guides of the 186 preset shape definitions of ECMA-376 Part 1, 5th edition, `eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml` (172 of them have formulas; the file defines `upDownArrow` twice and has no `upArrow`). One candidate file per preset was written as text, and the command below distilled them to the smallest input of each behaviour signature and minimized those, so the nine files here stand for all 172. No `.pptx` file and no presentation content.

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- seeds guide-formula --from <folder of the candidates>
```
