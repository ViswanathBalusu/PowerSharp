# Animation decks

What PowerPoint writes into `p:timing` (T20.01.01 and T20.01.03, spec 20 sections 5.1 to 5.6).

`New-AnimationDecks.ps1` makes the decks in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation; they were made on 2026-12-22. They are not in git: the corpus store holds them as `team-authored/<deck>` with the manual tag `feature:fixture-animations` (docs/testing/corpus.md). License MIT, author PowerSharp team, personal information removed.

| Deck | Content |
|---|---|
| animations-effects | 198 effects: the effect numbers from 1 to 149 that PowerPoint accepts, and those up to 53 as exits |
| animations-structures | Text by paragraph and by letter, a trigger, timing options, an after-effect, an effect sound, an audio clip with its commands, and a bookmark trigger |

`New-PlaybackDecks.ps1` makes these in the same installation, on the same day:

| Deck | Content |
|---|---|
| animations-playback | 38 slides: 19 playback settings, each for a sound and for a video |
| animations-paragraphs | Text with an effect for each paragraph, after a paragraph was deleted, inserted at two places, replaced and added |
| animations-repeats | The deck `animations-repeat` of the script with other values, opened and saved again by PowerPoint; see below |
| animations-chart-builds | The deck `animations-chart` of the script with builds of the chart, opened and saved again by PowerPoint; see below |

The object model refuses the repeats without a number and every build of a chart ("Invalid request"). For the last two decks the markup was therefore written by hand, with the elements of ECMA-376-1 (2016), and PowerPoint opened the decks, changed one value on the first slides (the rewind or the duration) and saved them. They show what PowerPoint accepts and how it writes it, not what its own dialog makes.

- Slide 1 of the repeats has `repeatCount="indefinite"` with the end condition `<p:cond evt="onNext" delay="0"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond>`, slide 2 the same without it.
- Slides 1 to 4 of the chart have `bld="series"`, `category`, `seriesEl` and `categoryEl`, with an effect for the background and for each part.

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

- **Playback of media.** The settings are on `p:cMediaNode` and its `p:cTn`: volume `vol`, mute `mute="1"`, hide `showWhenStopped="0"`, slides `numSld` (999 for all), loop `repeatCount="indefinite"`, rewind `fill="remove"` instead of `hold`. The media node has the start condition `indefinite`, and a sound also the end condition `onStopAudio` on the slide. There is no entry in `p:bldLst`.
- **Start of media.** A sound starts with the command `playFrom(0.0)` (preset 1), whose duration is that of the sound; a click on a video sends `togglePause` (preset 2, duration 1). As inserted, that command is in an interactive sequence of the frame itself. In the click sequence, `playFrom(0.0)` is an effect of the main sequence, and a video keeps its own sequence beside it. Without a timing (`PlayOnEntry` set to off, or only "hide" set) nothing is written.
- **Repeats.** `repeatCount` is the number times 1000: 0 is `0`, 1,000,000 is `1000000000`. A repeat for 5 seconds is `repeatDur="5000"`. PowerPoint reports a repeat without a number as -2147483648 and writes it back as it was.
- **Chart builds.** An index that does not apply is left out: `<a:chart bldStep="gridLegend"/>`, `<a:chart seriesIdx="0" bldStep="series"/>`. A chart as one object has `p:bldAsOne`.
- **Text by paragraph.** The effect of a deleted paragraph goes with it and the ranges after it move down; a new paragraph gets an effect of its own.

PowerPoint also read a deck in which PowerSharp had set another playback on each of the 38 slides, and one with paragraphs that PowerSharp had removed, moved and inserted. It reported the start, loop, rewind, hide, slides, volume and mute that were set, and the paragraph of every effect.

## Not covered

Builds of SmartArt, which the object model refuses, and what the dialogs of PowerPoint write for chart builds and for "until next click".
