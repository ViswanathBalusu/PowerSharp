# Review checklist: drawn charts

For the quarterly review of [ADR-0008](../../spec/adr/0008-latest-standards-policy.md), when [MS-OI29500], [MS-ODRAWXML] or ECMA-376 has a new revision (TR-CHR-038). What a file says is rechecked with [the checklist for the chart model](../recheck-charts.md); this one is about what is drawn when the file says nothing.

The register is [chart-rendering-defaults.json](../defaults/chart-rendering-defaults.json). `absentElements` has the meaning of each absent element with its clause, `parameters` has the distances, shares and limits that no standard gives.

1. Compare the revisions in `revisions` of the register with those that the publishers offer. If nothing is new, note the date of the check in the review and stop.
2. For [MS-OI29500], open the clause of each entry of `absentElements` in the new revision (`standard` names it; the numbers after 2.1 can move, those of ISO/IEC 29500 do not). Note each one whose text changed.
3. Look for new clauses of ISO/IEC 29500 section 21.2 in the new revision that say what Office does with an absent element or an absent value. Add an entry for each one that changes a drawing.
4. For [MS-ODRAWXML], read the change tracking section for `cx:`, `c14`, `c15` and `c16` elements that spec 17 section 5.4 uses.
5. Where the new text and PowerPoint differ, PowerPoint decides: open the fixture that `observation` names (see [the observations](../../notes/chart-observations.md)) in the current build. An entry without an observation needs a new fixture first.
6. When the build of PowerPoint in `observedWith` is no longer current, measure the parameters marked `measured` again with the charts of the corpus; those marked `estimate` have never been measured and come first.
7. Change the code, spec 16 table 5.14.1 or spec 17 section 6.1, and the register in one commit. `RenderingDefaultsRegisterTests` fails until they agree.
8. Run again: `PowerSharp.Rendering.Tests` with the filter `Charts`, the visual tests of the chart corpus, and `DefaultOutputGuardTests`. A changed picture needs the change of the standard as its reason.
9. Record the new revisions in the register, in [the standards index](../README.md) and in `tests/PowerSharp.Tests/Charts/StandardsRevisionTests.cs`.
