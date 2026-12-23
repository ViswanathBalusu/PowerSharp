# Decks of effect presets

What PowerPoint writes for the effects of the preset catalog, and what it changes with each edit of the animation pane (T20.10.03, T20.11, spec 20 sections 3.6 and 6).

The decks are made by `New-PresetDecks.ps1` (`animations-entrance`, `animations-exit`, `animations-emphasis` and `animations-paths`, with a slide for each effect and option, named `wipe-left`), `New-EditDecks.ps1` (`animations-edits`) and `New-BuildDecks.ps1` (`animations-builds`) in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation, on 2026-12-22. They are not in git: the corpus store holds them as `team-authored/<deck>` with the manual tags `feature:fixture-animation-presets` and `feature:fixture-animations` (docs/testing/corpus.md). License MIT, author PowerSharp team, personal information removed. `provenance.json` has a record of each; `docs/animation/preset-capture.md` has the procedure. `PresetTemplateConformanceTests` creates each effect again and compares it with its slide; `EditDeck` and `BuildDeck` in `tests/PowerSharp.Tests/Animation` make each edit and each build again. The edits of the shapes are in `corpus/animation/edits`.

`New-MoreDecks.ps1` makes `animations-paths-all` (a slide for each of the 64 motion paths), `animations-emphasis-options` (the emphasis effects with another color or font, named `colorBlend-color`) and `animations-media-verbs` (Media Play, Pause and Stop, and the verbs Edit and Open of a chart of Microsoft Graph). The verb effects have the number of the verb as `presetID`, a `p:cmd` of the type `verb` and an entry `p:bldOleChart`. No value of `MsoAnimDirection` is accepted by an emphasis effect, so that the instant and cycling color changes and the italic and underline styles have no slide.

## Slides of animations-edits

A pair of slides is one edit. The name of the first lists its effects: `c`, `w` and `a` start on a click, with and after the previous one; `:n` is another effect than Fade by its number in `MsoAnimEffect`, `x` an exit, and `@n` the shape, which otherwise has the number of the effect. The name of the second one is the edit, for example `trigger 2 a`. The slide `targets` has three effects on each kind of shape. The last pairs have an interactive sequence.

## Slides of animations-builds

Each slide has two shapes with the same text, one with a fill (2) and a text box (3), and rectangles without text (4, 5). The levels of the object model are 0 for one object, 1 for all paragraphs at once and 2 to 6 for the first to the fifth level.

| Name | What was done |
|---|---|
| `text 2 trigger 1` | An effect with the build 2 that starts on a click (1), with (2) or after (3) the previous one; `textbox 2` has it on the text box |
| `switch 0 to 2` | The build changed from 0 to 2 |
| `background`, `reverse`, `unit`, `advance` | The background off (0) or on (-1), the order reversed, letters (1) or words (2), and 1.5 seconds between the paragraphs; `of 2` is the build |
| `insert 2 level 1 of 2` | A paragraph put before the second one, with the level 1, into the build 2 |
| `after 1 of 2 in c w a c` | Dim (1), hide after (2) or hide on the next click (3) for the second of these effects |
| `sound` | A sound started or stopped |

## Observations

All are read from the files that PowerPoint saved.

- **Groups.** After an edit, the slide is as if the effects had been added anew in the new order with their triggers. A click effect that is removed leaves what started with or after it to the click before. The first effect of a slide can be a with or after effect; its click group then has a second condition, `onBegin` of the main sequence. One slide differs: after `w a c`, `move 1 3` leaves the first group the delay of its old place.
- **Interactive sequences.** The first click group has the delay 0, the later ones `indefinite`. Removing the last effect removes the sequence. Another trigger shape moves the effect to the sequence of that shape.
- **Delays of after groups.** The end of the group before: delay plus duration, times `repeatCount`, twice with `autoRev`. PowerPoint counts neither `spd` nor `repeatDur`. An effect of 1 ms (Appear) and one without an end (Transparency) count with their delay only.
- **Group numbers.** A new effect of a shape gets the highest `grpId` of the shape plus one, also when a lower one is free.
- **Build list.** Rectangles, titles, placeholders and text boxes get `grpId` and `p:bldP`, with `animBg="1"` when the shape has a fill or a line that shows. Connectors, pictures, tables and groups get neither, and no shape does for Change Fill Color.
- **Charts and SmartArt.** An effect gets `p:bldAsOne`, and each further one a group and an entry of its own. The object model refuses the builds of charts (`MsoAnimateByLevel` 7 to 11) and of SmartArt (12 to 28), so the markup of the dialog is not confirmed; `animations-chart-builds` has charts that a program wrote and PowerPoint read and saved.
- **Shapes that show nothing.** An effect of a shape without a fill, a line and text gets `nodePh="1"` and an end condition at its own begin, so that it does nothing; so does an emphasis effect that changes only the text (2, 3, 4, 5, 10, 15, 18, 28 and 31) on a shape without text, and that never gives `animBg`. When the shape gets text, a fill or a line, the mark goes (`corpus/animation/edits`).
- **Builds of text.** Every paragraph that is not empty has an effect of its own with one group number. A shape with a fill or a line has one more for its background (`p:bg`), first in entrances, emphasis effects and paths, last in exits. All at once: the first has the trigger, the others start with it. By level n: a paragraph of a level up to n starts on a click, a deeper one with the paragraph before it, and deeper ones at the very start with the background; the first effect keeps the trigger that was chosen. `build="p"` has `bldLvl` from the second level on.
- **Another build.** The effects are as if they had been added with that build, with the preset, the times, the after-animation and the iteration of the first one. `bldLvl` stays when the text is animated as one object or all at once afterwards.
- **Reverse, background and time.** `rev="1"` turns the groups of paragraphs around, and the paragraphs in them; the background keeps its place. The background off removes its effect and `animBg`, and either choice writes `autoUpdateAnimBg="0"`. A time between the paragraphs (`advAuto`) is also the delay of every effect, and all start after the previous one.
- **One paragraph.** The object model gives an effect of a single paragraph a group and an entry of its own, without `build`. When PowerPoint opens that file, the effect is one of the whole text. With `build="p"`, which PowerSharp writes, the paragraph stays.
- **New paragraphs.** A paragraph that is put into a build gets a copy of the effect of the paragraph directly behind it, or of the last one at the end, and none when that paragraph has none. It starts on a click or with the previous one by its level; an after effect stays one.
- **After-animation.** A node in `p:subTnLst` without an ID: `p:animClr` of `ppt_c` to dim, `p:set` of `style.visibility` to hide, with `masterRel="nextClick"`, or `sameClick` and the end of the effect as its start. No click group is made for it, also when the effect is the last one.
- **Sounds.** `p:audio` in `p:subTnLst`, before the after-animation, starts with the effect and ends with `onStopAudio`; to stop the sound of before, there is the event command `onstopaudio`. When the object model imports a sound, it also turns the effect into Appear.
- **Durations.** A new duration keeps the proportions of the behaviors, rounded half to even. A `p:set` of 1 ms stays 1 ms; one at the end of the effect stays at its end, so that Appear with 3 s has the delay 2999.
- **Motion paths.** The path does not depend on the size of the shape: a shape of 480 by 240 points gets the same numbers as one of 240 by 120.
- **Settings.** `repeatCount`, `repeatDur`, `autoRev`, `spd`, `accel`, `decel` and `restart` go to the node of the effect; rewind is `fill="remove"`.

## Not covered

The object model accepts every direction for Box, Circle, Diamond and Plus; the slides have In and Out. The object model refuses a direction for Change Fill Color, so only the gradual one has a slide. It keeps `opacity: 0.5` in `prLst` of Transparency when the amount changes, while `style.opacity` follows; PowerSharp writes both alike. A path that is edited through the object model keeps the number of its preset; PowerSharp writes a custom path with `presetID="0"`, as [MS-PPT] numbers it.
