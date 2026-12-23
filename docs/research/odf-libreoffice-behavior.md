# What LibreOffice Impress does with ODF animations, notes, comments and settings

Observed on 2026-12-23 with LibreOffice 26.8.3.1 on Windows, on files that the team made (ADR-0006): PowerSharp or a hand-written file was the input, LibreOffice opened it without a
window and saved it as flat ODF and as PPTX. No product code, resource or string table was read. The notes explain choices of S23.12 and S23.13 and of the tables of spec 23 sections
5.10 to 5.13; the identifiers of the presets are in [odf-animation-presets.md](odf-animation-presets.md).

## Animations

- Tree: `anim:par` (`timing-root`), `anim:seq` (`main-sequence`), a click (`anim:par` with `smil:begin="next"`, or `0s` for what starts with the page), a group, the effect. In an
  `interactive-sequence` each click has `smil:begin="<shape>.click"`.
- An effect that runs through the text is itself the `anim:iterate`, with the target on it and none on its behaviors.
- Dim is `anim:animateColor` with `smil:attributeName="dim"`. Hiding on the next click is an `anim:set` to `hidden` without `smil:begin`; hiding after the effect has
  `smil:begin="<effect>.end"`. A set to `hidden` that is neither therefore needs `smil:begin="0s"`.
- A sound is `anim:audio` with `smil:begin="<effect>.begin"` and `smil:end="stop-audio"`; stopping the sound before is `anim:command` `stop-audio`.
- Lost when it reads PPTX: iteration from the last letter, the speed of a behavior, the target `background`, the number of an OLE verb. An interval of 10 % is written as 0.1 s
  whatever the effect takes. `fill.on` becomes `FillOn` with an empty value.
- A tree with fly-in and dim, fade by word, spin, hide on click and after the effect, a sound and its end, a motion path, grow, an interactive wipe and a page transition that PowerSharp
  wrote was opened and saved again with every node kept; only the `xml:id` numbers changed. Whether it plays was not watched.

## Transitions

- The style has only slow, medium and fast. The exact duration is in the page-level `anim:transitionFilter` (1.25 s came back to PPTX), next to `smil:begin="<page>.begin"`.
- An automatic page is written to PPTX with its time and with the advance on click left on. A time of 3.5 s in PPTX is read as 3 s.
- Lost when it reads PPTX: no advance on click, the end of the sound before, the direction of zoom, vortex, ripple and glitter, and most transitions of PowerPoint 2010 and 2013. Rotate
  becomes the subtype of cube, orbit that of box. Left and right of push, cover and pull are not exchanged, and left up of strips is wrong; PowerSharp follows the meaning of SMIL, not this.
- Legacy styles that it drops when it reads them: `counterclockwise`, `wavyline-*`, `spiralin-*`, `spiralout-*`, `interlocking-*`, `fly-away`, `open`, `close`, `melt`.

## Notes, comments, metadata, settings and shows

- It repeats the notes page in every master page.
- It drops `office:name`, `loext:parent-name` and `loext:resolved` of comments, so replies become comments of their own, and writes `0000-00-00T00:00:00` for a comment without a date.
- Its PPTX export takes times without an offset as UTC, joins keywords with a space and writes a time property as text.
- An endless show with a pause (kiosk) loses the pause in PPTX. A page that a show names and that does not exist is dropped without a word. The end-slide display is not written again.
- `settings.xml` has no `ZoomType` or `ZoomFactor`; print items start with `IsPrint`, and `SlidesPerHandout` has the handout layout.
