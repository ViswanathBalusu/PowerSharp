# Animation settings of PowerPoint 97 in newer versions

T22.14.03 (FR-PPT-202) needs a preset for each `animEffect` and `animEffectDirection` of the `AnimationInfoAtom` ([MS-PPT] 2.8.2), and the rules for the other fields of the atom. [MS-PPT] names the effects and leaves their form in the newer timing model open, so the tables below were measured. `LegacyEffectTable` holds the first one in code and `LegacyAnimationConverter` the rules.

## Method

1. PowerPoint 16.0 build 20625 (Office Home & Business 2019 retail, 32-bit) saved a deck with one animated shape on most slides as PPT.
2. The team rewrote the atoms in that file, one combination of fields on each slide, and changed the stored hashes (`HashCodeAtom` and `RoundTripAnimationHashAtom12Atom`), so that the newer timing in the file counts as outdated. A deck that PowerPoint only saves and opens again does not show the conversion, because PowerPoint then takes the newer timing.
3. PowerPoint opened the rewritten file and saved it as PPTX. The `p:timing` elements of the PPTX file are the result.

The decks are `ppt-animation-legacy` (whole text) and `ppt-animation-legacy-text` (the same with the text by words) of the team corpus, each with the conversion of PowerPoint. `LegacyAnimationConverterTests` compares all their slides but slide 4 (see below the table) and the five with media that only a click plays, and has one case for each row below. More decks with the text by letters, with media, OLE objects, sounds and an animated master gave the rules for those and are not in the corpus.

## Effects

All effects are entrances (`presetClass="entr"`). The slide is the one in `ppt-animation-legacy`. Slides 1 to 3 have the directions of `animEffect` 0, and the slides follow the order of the table.

| `animEffect` | `animEffectDirection` | Preset | Subtype | Duration (ms) |
|---|---|---|---|---|
| 0x00 Cut | 0 | 1 Appear | 0 | at once |
| 0x00 Cut | 1, 2 (through black) | 0 | 0 | at once |
| 0x01 Random | 0 | 24 Random Effects | 0 | at once |
| 0x02 Blinds | 0, 1 | 3 Blinds | 5, 10 | 500 |
| 0x03 Checker | 0, 1 | 5 Checkerboard | 10, 5 | 500 |
| 0x04 Cover | 0–7 | 0 | 0 | at once |
| 0x05 Dissolve | 0 | 9 Dissolve In | 0 | 500 |
| 0x06 Fade through black | 0 | 0 | 0 | at once |
| 0x07 Uncover | 0–7 | 0 | 0 | at once |
| 0x08 Random bars | 0, 1 | 14 Random Bars | 10, 5 | 500 |
| 0x09 Strips | 4, 5, 6, 7 | 18 Strips | 9, 3, 12, 6 | 500 |
| 0x0A Wipe | 0, 1, 2, 3 | 22 Wipe | 2, 4, 8, 1 | 500 |
| 0x0B Box | 0, 1 | 4 Box | 32, 16 | 500 |
| 0x0C Fly | 0, 1, 2, 3 | 2 Fly In | 8, 1, 2, 4 | 500 |
| 0x0C Fly | 4, 5, 6, 7 | 2 Fly In | 9, 3, 12, 6 | 500 |
| 0x0C Fly | 8, 9, 10, 11 | 12 Peek In | 8, 4, 2, 1 | 500 |
| 0x0C Fly | 12, 13, 14, 15 | 7 Crawl In | 8, 1, 2, 4 | 5000 |
| 0x0C Fly | 16, 17, 18, 19, 20, 21 | 23 Zoom | 16, 272, 32, 288, 528, 36 | 500 |
| 0x0C Fly | 22, 23, 24, 25, 26 | 17 Stretch | 10, 8, 1, 2, 4 | 500 |
| 0x0C Fly | 27 | 19 Swivel | 10 | 5000 |
| 0x0C Fly | 28 | 15 Spiral In | 0 | 1000 |
| 0x0D Split | 0, 1, 2, 3 | 16 Split | 42, 26, 37, 21 | 500 |
| 0x0E Flash | 0, 1, 2 | 11 Flash Once | 0 | 75, 500, 1000 |
| 0x11 Diamond | 0 | 8 Diamond | 32 | 500 |
| 0x12 Plus | 0 | 13 Plus | 32 | 500 |
| 0x13 Wedge | 0 | 20 Wedge | 0 | 500 |
| 0x1A Wheel | 1, 2, 3, 4, 8 | 21 Wheel | the direction | 500 |
| 0x1B Circle | 0 | 6 Circle | 32 | 500 |

"At once" is a `p:set` of the visibility with a duration of 1 ms that starts after 499 ms. The preset ID 0 stands for effects that the newer timing has no preset for.

For 0x01 Random, PowerPoint also writes a `p:anim` of 1 ms with an empty `to` and an empty `p:attrName`. It changes nothing, and the reader leaves it out.

For media that only a click plays, PowerPoint writes the interactive sequence before the audio node; the reader has the two in the other order.

PowerPoint refuses a file whose atom has a value that [MS-PPT] does not define, so there is no evidence for those. The reader makes the shape appear and reports `PS2206`.

## The other fields

| Field | Result |
|---|---|
| `orderID` | The order of the effects, from 0. Equal numbers keep the order of the shapes in the drawing. −1 and −2 give no animation. |
| `fAutomatic`, `delayTime` | The effect starts after the previous one (`afterEffect`) with the delay; otherwise on a click without a delay. The effects of one paragraph group have the delay all. |
| `animBuildType` 0, 0xFE | No entrance. |
| `animBuildType` 1 | The shape as a whole. Without `fAnimateBackground`, a shape with a fill or a line animates its text only (`p:charRg` from 4294967295 to 4294967295); a text box still animates as a whole. |
| `animBuildType` 2–6 | One effect for each paragraph. A paragraph of the level 1–5 (type − 1) or a higher one starts a group; the deeper ones run with it. With `fAnimateBackground` the shape (`p:bg`) comes first, as a step of its own. |
| `fReverse` | The paragraphs come in reverse order, also inside a group. |
| `textBuildSubEffect` 1, 2 | `p:iterate` by word or letter with an interval of 100%. The duration of 75, 500, 1000 or 5000 ms becomes 75, 300, 750 or 1000 ms for words and 75, 75, 500 or 750 ms for letters. For the presets 1 and 24 the interval is an absolute time of 300 or 75 ms. The set starts 1 ms before the end of the new duration. Between the paragraphs of a shape the group delay grows by the delay and the duration of one word or letter. When an automatic effect of another shape follows such a text, PowerPoint counts no time for it (group delay 0, two slides); after an effect on the whole text it counts the duration. |
| `animAfterEffect` 1 | A color animation of `ppt_c` to `dimColor` on the next click. Color index 7 is the followed-hyperlink color of the scheme and 0xFE an RGB color. |
| `animAfterEffect` 2, 3 | The shape is hidden on the next click, or at the end of the effect. |
| `fSound`, `fStopSound` | An audio node, or the command `onstopaudio`, in the sub-effects of every effect of the shape. |
| `fPlay` on media | A step of its own after the entrance, with the same start and delay: `playFrom(0.0)`, preset class `mediacall`, preset 1. The media node has 80% volume, plays without end for `fLoop` and is removed at its end for `fRewind` of the `ExMediaAtom`. `slideCount` above 1 is `numSld`, and bit 12 of the flags hides the frame while it does not play. |
| `fPlay` on an OLE object | A step of its own after the entrance: the command `oleVerb`, preset class `verb`, preset ID `oleVerb`. |
| Builds | Each text shape has a `p:bldP` with `grpId="0"` and `autoUpdateAnimBg="0"`, in the order of the shapes. Lines, groups, pictures and media have none. |
| Masters | The placeholders of a master have the effects and, for builds by paragraph, a template (`p:tmpl`) for each level. Slides without atoms get no timing. |

## Which records PowerPoint takes

`HashCodeAtom` (0x2B00) and `RoundTripAnimationHashAtom12Atom` (0x2B0D) hold the same hash, that of [MS-PPT] 2.11.8 over the `AnimationInfoAtom` records of the page. Media shapes without such a record count with 28 zero bytes. This gives the stored value for 411 of 415 pages of the team's decks. The other four have an animated chart and no atom; changing either value there makes PowerPoint drop the timing, and what the round-trip hash covers on such pages is open.

When the hash is not the one of the records, PowerPoint converts the records and ignores the newer timing.
