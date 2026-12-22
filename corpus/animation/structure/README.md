# Structure of click effects

How PowerPoint nests effects in `p:timing` (T20.09.06, spec 20 section 6.2).

`New-StructureDecks.ps1` makes the deck `animations-sequences` in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation; it was made on 2026-12-22. It is not in git: the corpus store holds it as `team-authored/animations-sequences` with the manual tag `feature:fixture-animations` (docs/testing/corpus.md). License MIT, author PowerSharp team, personal information removed.

The test is `tests/PowerSharp.Conformance/Animation/CanonicalStructureObservationTests.cs`. It also reads the decks of `corpus/animation/timing`.

## Observations

All of them are read from the file that PowerPoint saved. A group is written as its delay in milliseconds and its effects with theirs; a bar is between click groups, a slash between sequences.

| Slide | Triggers | Groups |
|---|---|---|
| 1 | click, click, click | 0: click 0 \| 0: click 0 \| 0: click 0 |
| 2 | click (1 s), with (2 s, delay 500), after, with (delay 1250), after, click | 0: click 0, with 500; 2500: after 0, with 1250; 4250: after 0 \| 0: click 0 |
| 3 | with, after, click | 0: with 0; 500: after 0 \| 0: click 0 |
| 4 | after, with, after | 0: after 0, with 0; 500: after 0 |
| 5 | click, after, after, click | 0: click 0; 500: after 0; 1000: after 0 \| 0: click 0 |
| 6 | click, with / a trigger with two clicks and an after / a second trigger | 0: click 0, with 0 / 0: click 0 \| 0: click 0; 500: after 0 / 0: click 0 |
| 7 | click with 3 repeats, after with auto-reverse, after | 0: click 0; 1500: after 0; 2500: after 0 |

- **Delay of a later group.** It is the end of the group before it, counted from the start of the click group. The end counts the delay, the duration, the repeats and the auto-reverse of every effect (slides 2 and 7).
- **Click group.** `p:par` whose `p:cTn` has `fill="hold"` and the start condition `delay="indefinite"`. In an interactive sequence the first one has `delay="0"`, because the click on the trigger starts the sequence; later ones have `indefinite`.
- **First effect with or after the previous one** (slides 3 and 4). The click group has a second start condition `<p:cond evt="onBegin" delay="0"><p:tn val="2"/></p:cond>`, where 2 is the node of the main sequence.
- **Node types.** Only `mainSeq`, `interactiveSeq`, `clickEffect`, `withEffect` and `afterEffect` are written. The levels between them have no `nodeType`; `clickPar`, `withGroup` and `afterGroup` were not seen.
- **Interactive sequences.** One for each trigger shape, after the main sequence. The start condition of the sequence and its `p:nextCondLst` name the shape with `evt="onClick"`.
- **Group IDs.** A second effect on the same shape has `grpId="1"`, and the entries of `p:bldLst` are ordered by shape ID and group ID.
