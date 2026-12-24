# Combinations of chart groups that the editing rules do not allow

Files can hold them, and the rules R1 to R7 of [spec 16 §6.5](../../../docs/spec/16-charts-model-data.md) bind only edits (FR-CHM-245, T16.18.08). No package is in git: `tests/PowerSharp.Conformance/Charts/PresetConformanceTests.cs` makes them from new charts of PowerSharp by putting the groups of one plot area into another.

| Combination | Groups | Rule |
|---|---|---|
| A 3D group beside a 2D one | clustered columns and 3D columns on the same axes | R1, `Mixed2DAnd3D` |
| A pie beside columns | clustered columns and a pie | R4, `AxesNotCombinable` |
| A third pair of axes | columns, lines and areas, each with axes of its own | R7, `TooManyAxisGroups` |

Each is valid against the schema, is read with all groups, keeps its chart part byte for byte when nothing changes, and is written with all groups and axes after an edit. `Describe` has the note `combinationRule:<rule>` at the level `Full` only.

PowerPoint did not open these files; what it does with them is not known.

Author: PowerSharp team. License: CC0-1.0.
