# Records that PowerPoint writes in a PPT file

The writer stories S22.19 and S22.20 have to produce what PowerPoint expects. This note lists what PowerPoint 16.0 build 20625 (Office Home & Business 2019 retail, 32-bit) wrote. The source is the 19 PPT decks that the reader stories T22.04, T22.08, T22.12 and T22.15 made with PowerPoint scripts. The order and the values below are read from their records. Nothing here was tried in the other direction: no file of ours was opened in PowerPoint yet.

## Placeholder text is not in the slide list

FR-PPT-319 and FR-PPT-400 say that title and body text goes to the slide list with an `OutlineTextRefAtom` in the shape, "as PowerPoint does". This build does not do so: none of the 19 decks has a text in a `SlideListWithTextContainer` or an `OutlineTextRefAtom`. The text of every placeholder is in its client text box, and `SlidePersistAtom.cTexts` is 0. Decide this before T22.19.04 and correct the two requirements if the client text box is chosen. The reader accepts both forms.

## Persist objects

The order in the stream is: document, main masters (all of them first, then the content masters of the first master, then those of the second), notes master, slides, notes pages, object storages, `PersistDirectoryAtom`, `UserEditAtom`. The files have one user edit.

## Document container

Children in this order; those in brackets are there only when they have content.

1. `DocumentAtom` (version 1, 40 bytes). `serverZoom` is 5/10 or 1/2.
2. [`ExObjListContainer`]. Its atom holds the largest `exObjId`.
3. `DocumentTextInfo` (`Environment`): `Kinsoku` (instance 2) with `KinsokuAtom` (instance 3, value 1); font collection; `TextCharFormatExceptionAtom` `80 00 40 00 00 00 00 00`; `TextParagraphFormatExceptionAtom` `00 00 00 08 2E 00 00 00 02 00 00 00`; `TextSpecialInfoDefaultAtom`; `TextMasterStyleAtom` of type 4.
4. [`SoundCollectionContainer`] (instance 5).
5. `DrawingGroupContainer`.
6. `SlideListWithText` instance 1 (masters).
7. `DocInfoList`: [view records], then one `ProgTags` with [string tags], `___PPT12`, `___PPT10` and [`___PPT9`].
8. `HeadersFooters` instance 3 (slides), then instance 4 (notes).
9. `SlideListWithText` instance 0 (slides).
10. [`SlideListWithText` instance 2 (notes)].
11. [`SlideShowDocInfoAtom`] (version 1, 80 bytes), [`NamedShows`]. No deck has these together with item 10, so the order of the two items is not measured.
12. [`RoundTripCustomTableStyles12Atom`], `EndDocumentAtom` (empty).

A `FontEntityAtom` has the font index as its instance. The last four bytes for Calibri are `00 00 04 22`, for Arial `00 00 04 00`.

`SlidePersistAtom.flags` is 0 for masters. For slides and notes it is 4; one slide without shapes has 0. Slide identifiers start at 256, and notes identifiers also start at 256 in a list of their own. Master identifiers start at 0x80000000.

## Main masters and content masters

`SlideAtom` (geometry 1, placeholder types `01 02 07 09 08`, no master, flags 2); one or more `ColorSchemeAtom` of instance 6; `TextMasterStyleAtom` of the types 0, 1, 2, 4, 5, 6, 7, 8; `RoundTripOArtTextStyles12Atom`; `Drawing`; `ColorSchemeAtom` of instance 1; [`CString` instance 3, the name]; `ProgTags`; `RoundTripTheme12Atom`; `RoundTripColorMapping12Atom`; then

- on a main master: `RoundTripOriginalMainMasterId12Atom`, `CString` instance 2 (template name);
- on a content master: `RoundTripContentMasterInfo12Atom`, whose instance is the number of the layout, `RoundTripCompositeMasterId12Atom`, `CString` instance 2.
- PowerPoint also keeps some layouts as `RoundTripContentMasterInfo12Atom` records inside the main master, with `RoundTripContentMasterId12Atom` on the slides (seen in `ppt-review`, `ppt-views`, `ppt-media`, `ppt-ole` and `ppt-browse`). Our writer always uses separate content masters.

The two identifier atoms hold a small number (1 for the first master). It links masters, layouts and slides and is not the master identifier of the slide list. A content master repeats the drawing of its main master, that is the title, body, date, footer and slide number placeholders; the placeholders of the layout itself are only in the XML of the round-trip record. No deck has a title master, so its form is not known from here.

Style levels 2 to 5 of the types 0, 1, 2 and 4 hold only what differs from the level in front of them. The types 5 to 8 hold a level number in front of each level and what differs from the title or body type.

## Slides and notes pages

A slide has `SlideAtom` (geometry 0x10 and no placeholder types on all 661 slides, whatever their layout; flags 7, on three slides 3), [`SlideShowSlideInfoAtom`, 16 bytes], `Drawing`, `ColorSchemeAtom` instance 1, [`CString` instance 3], `ProgTags`, `RoundTripCompositeMasterId12Atom`. The color scheme is there even when it is the one of the master; FR-PPT-403 asks for less.

`NotesAtom` has version 1. On the notes master its slide reference is 0x80000000 and its flags are 2; on a notes page they are the slide identifier and 7.

## Drawings and shape identifiers

- Drawing number *n* has the cluster *n*. Its patriarch is shape 1024 × *n*, and 1024 × *n* + 1 is kept for the background shape even when there is none. The other shapes follow.
- `OfficeArtFDG.csp` counts the patriarch and the shapes without the background; `spidCur` is the last identifier used. `cspidCur` of the cluster is `csp` + 1. `cspSaved` of the `OfficeArtFDGGBlock` is the sum of `csp`, `cidcl` the number of clusters + 1.
- The background shape stands behind the `OfficeArtSpgrContainer`, not in it.
- Flags of `OfficeArtFSP`: patriarch 0x005, background 0xC00, placeholders of masters 0xA00, placeholders of slides and notes pages 0x220. Date, footer and number items of a notes page are text boxes (type 0xCA) with 0xA00 and a `RoundTripHFPlaceholder12Atom` in place of a `PlaceholderAtom`.
- The small client anchor is top, left, right, bottom.
- `PlaceholderAtom.position` counts from 0 on masters and notes pages and is -1 on slides.
- The default properties of the `DrawingGroup` are `81 01 04 00 00 08 83 01 00 00 00 08 BF 01 10 00 10 00 C0 01 01 00 00 08 FF 01 08 00 08 00 01 02 02 00 00 08`, followed by `OfficeArtSplitMenuColorContainer` with `04 00 00 08 01 00 00 08 02 00 00 08 F7 00 00 10`.

## Text

The order in a text box is `TextHeaderAtom`, characters, `StyleTextPropAtom` or on a master `MasterTextPropAtom`, meta-characters, `TextSpecialInfoAtom`, `TextRulerAtom`. An atom of characters is left out when the text is empty; the style and special information atoms then still cover one character. Every run list covers the text and its terminating character.

A slide number, date, footer or header field is one character `*`. PowerPoint writes it as `TextCharsAtom`, although it fits in a `TextBytesAtom`.
