# Edits of animated shapes

What PowerPoint does to the effects of a slide when its shapes are deleted, grouped, copied or changed (T20.13.03 to T20.13.06, spec 20 section 4.13).

`New-ShapeEditDecks.ps1` makes the deck `animations-shape-edits` in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation, on 2026-12-22. It is not in git: the corpus store holds it as `team-authored/animations-shape-edits` with the manual tag `feature:fixture-animations`. License MIT, author PowerSharp team, personal information removed. Its record is in `corpus/animation/presets/provenance.json`.

A pair of slides is one edit: `before 3: New-Base` is the slide as it was, and `after 3: delete A` the same one after the edit. On the slides `New-Base`, the rectangle A has a fade on a click and a spin on a click, B a fade with it, C a fade after it, and a click on B starts a spin of C.

## Observations

All are read from the file that PowerPoint saved.

- **Deleting.** The effects of the shape go, with their entries in the build list, and the others keep their triggers: without the click effect of A, B starts with the slide. The effects that a click on the shape started stay: they go to the end of the main sequence and start on a click.
- **Grouping.** The effects of the members go as if the members had been deleted, and those that a click on a member started go to the main sequence. Shapes that are not in the group keep theirs. Ungrouping does not bring them back.
- **Ungrouping.** The effects of the group go, and what a click on it started goes to the main sequence. The effects of a group have no `grpId` and no entry in the build list.
- **Deleting a member.** A group of two is dissolved by it, and loses its effects.
- **Duplicating a shape.** The copy gets the effects of the original at the end of the main sequence, with their triggers. What a click on the original starts is not copied. A duplicated slide has the same timing and the same shape IDs.
- **Another layout.** Placeholders with content keep their effects, also when the layout does not have them. Empty placeholders go with their effects, and those that the layout has come back as new shapes without one. PowerSharp keeps an empty placeholder that the layout has, and its effect.
- **Shapes that begin or stop to show something.** An effect of a shape without a fill, a line and text has `nodePh="1"` and ends as it begins. With text, a fill or a line the mark goes; with a fill or a line, `p:bldP` gets `animBg="1"`. Taking everything away brings the mark back.

## Not covered

PowerPoint without a window refuses edits of SmartArt nodes, so there is no slide for them. Copying a shape to another slide needs the clipboard, which the scripts leave alone.
