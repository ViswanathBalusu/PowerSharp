# Animation decks

What PowerPoint writes into `p:timing` (T20.01.01 and T20.01.03, spec 20 sections 5.1 to 5.6).

`New-AnimationDecks.ps1` makes the decks in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation; they were made on 2026-12-22. They are not in git: the corpus store holds them as `team-authored/<deck>` with the manual tag `feature:fixture-animations` (docs/testing/corpus.md). License MIT, author PowerSharp team, personal information removed.

| Deck | Content |
|---|---|
| animations-effects | 198 effects: the effect numbers from 1 to 149 that PowerPoint accepts, and those up to 53 as exits |
| animations-structures | Text by paragraph and by letter, a trigger, timing options, an after-effect, an effect sound, an audio clip with its commands, and a bookmark trigger |

Tests with these decks and every other deck of the corpus: `tests/PowerSharp.Conformance/Animation/TimingRoundTripTests.cs`. Markup that PowerPoint does not write comes from `TimingSamples` in `tests/PowerSharp.TestUtilities/Builders`; the tests put it into decks that they make.

## Observations

All of them are read from the files that PowerPoint saved.

- **Bookmark trigger.** The whole `p:timing` is in `mc:AlternateContent`, whose choice requires `p14`. The interactive sequence has `<p:cond evt="onMediaBookmark" delay="0"><p:tgtEl><p14:bmkTgt spid="3" bmkName="Here"/></p:tgtEl></p:cond>` in both `p:stCondLst` and `p:nextCondLst`. The fallback is the same timing without that sequence and without its build entry.
- **Media.** The commands are `p:cmd` with `type="call"` and `cmd` `playFrom(0.0)`, `togglePause` or `stop`, in effects of the class `mediacall` with the preset IDs 1, 2 and 3. The clip has `p:audio` with `p:cMediaNode vol="80000"` in the root, after the main sequence.
- **Effect sound.** `p:audio` in `p:subTnLst` with `p:sndTgt`. Its `p:cTn` has no `id`, although it is a time node.
- **Dim after an effect.** `p:animClr` in `p:subTnLst`.
- **Text by letter.** `p:iterate type="lt"` with `p:tmPct val="10000"`.
- **Order of builds.** The entries of `p:bldLst` are in ascending order of the shape ID on every slide. On the first slide of animations-structures this differs from the order in which effects refer to the shapes (3 before 2).
- **Random Effects** (preset ID 24) has an empty `p:attrName` and `to=""`.

## Not covered

Charts and SmartArt with builds (a chart needs Excel, and SmartArt could not be added without a window), and "repeat until next click", which the object model did not accept.
