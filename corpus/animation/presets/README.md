# Decks of effect presets

What PowerPoint writes for the effects of the preset catalog, and what it changes with each edit of the animation pane (T20.10.03, T20.11, spec 20 sections 3.6 and 6).

The decks are made by `New-PresetDecks.ps1` (one for each effect and option) and `New-EditDecks.ps1` (`animations-edits`) in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation, on 2026-12-22. They are not in git: the corpus store holds them as `team-authored/<deck>` with the manual tags `feature:fixture-animation-presets` and `feature:fixture-animations` (docs/testing/corpus.md). License MIT, author PowerSharp team, personal information removed. `provenance.json` has a record of each; `docs/animation/preset-capture.md` has the procedure. `PresetTemplateConformanceTests` creates each effect again and compares it with its deck; `EditDeck` in `tests/PowerSharp.Tests/Animation` makes each edit again.

## Slides of animations-edits

A pair of slides is one edit. The name of the first lists its effects: `c`, `w` and `a` start on a click, with and after the previous one; `:n` is another effect than Fade by its number in `MsoAnimEffect`, `x` an exit, and `@n` the shape, which otherwise has the number of the effect. The name of the second one is the edit, for example `trigger 2 a`. The slide `targets` has three effects on each kind of shape. The last pairs have an interactive sequence.

## Observations

All are read from the files that PowerPoint saved.

- **Groups.** After an edit, the slide is as if the effects had been added anew in the new order with their triggers. A click effect that is removed leaves what started with or after it to the click before. The first effect of a slide can be a with or after effect; its click group then has a second condition, `onBegin` of the main sequence. One slide differs: after `w a c`, `move 1 3` leaves the first group the delay of its old place.
- **Interactive sequences.** The first click group has the delay 0, the later ones `indefinite`. Removing the last effect removes the sequence. Another trigger shape moves the effect to the sequence of that shape.
- **Delays of after groups.** The end of the group before: delay plus duration, times `repeatCount`, twice with `autoRev`. PowerPoint counts neither `spd` nor `repeatDur`. An effect of 1 ms (Appear) and one without an end (Transparency) count with their delay only.
- **Group numbers.** A new effect of a shape gets the highest `grpId` of the shape plus one, also when a lower one is free.
- **Build list.** Rectangles, titles, placeholders and text boxes get `grpId` and `p:bldP`, with `animBg="1"` when the shape has a fill or a line that shows. Connectors, pictures, tables and groups get neither, and no shape does for Change Fill Color.
- **Charts and SmartArt.** An effect that is added through the object model is split into one for each part (`p:bldSub`; for a chart the background and the rest, for SmartArt each node). PowerSharp animates the graphic as one object, with `p:bldAsOne`, as in slide 5 of `animations-chart-builds`; builds by part belong to S20.12.
- **Shapes that show nothing.** An effect of a rectangle without a fill, a line and text gets `nodePh="1"` and an end condition at its own begin, so that it does nothing. PowerSharp does not write that, because the shape can get its text later.
- **Durations.** A new duration keeps the proportions of the behaviors, rounded half to even. A `p:set` of 1 ms stays 1 ms; one at the end of the effect stays at its end, so that Appear with 3 s has the delay 2999.
- **Motion paths.** The path does not depend on the size of the shape: a shape of 480 by 240 points gets the same numbers as one of 240 by 120.
- **Settings.** `repeatCount`, `repeatDur`, `autoRev`, `spd`, `accel`, `decel` and `restart` go to the node of the effect; rewind is `fill="remove"`.

## Not covered

The object model refuses a direction for Change Fill Color, so only the gradual one has a deck. It keeps `opacity: 0.5` in `prLst` of Transparency when the amount changes, while `style.opacity` follows; PowerSharp writes both alike. A path that is edited through the object model keeps the number of its preset; PowerSharp writes a custom path with `presetID="0"`, as [MS-PPT] numbers it.
