# Diagnostic codes PS2201 to PS2264

What loading and saving says about binary PowerPoint files (spec 22). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS2201

- Name: `CurrentUserMissingOrInvalid`
- Meaning: Current User missing or invalid; user edit recovered by scanning.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do if the deck is complete; the last edit was found by a scan. The next save repairs the file.

## PS2202

- Name: `UserEditChainCycleOrOverflow`
- Meaning: User-edit chain cycle or overflow; directory built from the edits read.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the last changes of the deck, because an older state of the file can have been read. The next save repairs the file.

## PS2203

- Name: `InvalidPersistDirectoryEntryOrPersist`
- Meaning: Invalid persist directory entry or persist object kind mismatch; reference dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Compare the slides with the source; the object that the message names was not found.

## PS2204

- Name: `RecordLengthExceedsItsParent`
- Meaning: Record length exceeds its parent or structure; record clamped or skipped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the slide that the message names; what followed in the damaged record was not read.

## PS2205

- Name: `UnknownOrMisplacedRecordPreserved`
- Meaning: Unknown or misplaced record preserved.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do for a deck that stays a PPT. The record is not in a file of another format.

## PS2206

- Name: `UnexpectedRecordVersionInstanceOrDuplicate`
- Meaning: Unexpected record version, instance or duplicate property accepted.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do.

## PS2207

- Name: `TextStyleRunsDoNotCover`
- Meaning: Text style runs do not cover the text; runs repaired.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the formatting at the end of the text that the message names.

## PS2208

- Name: `BrokenSlideMasterOrNotesReference`
- Meaning: Broken slide, master or notes reference; default used or ID renumbered.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the layout or the notes of the slide that the message names and assign them again if they are wrong.

## PS2209

- Name: `MissingOrUnreadableBlip`
- Meaning: Missing or unreadable blip; empty picture placeholder.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Insert the picture again; the message names the place.

## PS2210

- Name: `BlipOrStorageDecompressionFailed`
- Meaning: Blip or storage decompression failed or size mismatch.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Insert the picture or the object again; the message names the place.

## PS2211

- Name: `RoundTripRecordOrMetroBlobChecksum`
- Meaning: Round-trip record or metroBlob checksum mismatch; binary data used.
- Severity: info
- Raised by: reading or writing a file

Remediation: Check the shape or the theme that the message names. An old program changed the deck, so the newer description was not used.

## PS2212

- Name: `RoundTripRecordContentInvalid`
- Meaning: Round-trip record content invalid; ignored.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the shape or the theme that the message names; the plain data of the old format was used.

## PS2213

- Name: `LayoutThemeOrDerivedMasterSynthesized`
- Meaning: Layout, theme or derived master synthesized.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do. Old files have no layouts and themes, so they were made from the masters.

## PS2215

- Name: `ExtendedTimingInvalid`
- Meaning: Extended timing invalid; legacy animation used.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the animations of the slide that the message names in a slide show.

## PS2218

- Name: `PowerPoint95`
- Meaning: PowerPoint 95 (or older) file not supported.
- Severity: error
- Raised by: reading or writing a file

Remediation: Open the file in a program that reads PowerPoint 95 files, save it as PPT or PPTX and load that.

## PS2219

- Name: `PICTPictureKeptWithoutDecoding`
- Meaning: PICT picture kept without decoding.
- Severity: info
- Raised by: reading or writing a file

Remediation: Convert the picture to PNG in another program and replace it with `replaceImage` if it has to be drawn.

## PS2220

- Name: `IncrementalSavesFlattenedIntoOneUser`
- Meaning: Incremental saves flattened into one user edit.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do. Earlier states of the file are not in it any more.

## PS2221

- Name: `SchemeColorIndexOutOfRange`
- Meaning: Scheme color index out of range.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Set the color of the element that the message names again.

## PS2223

- Name: `OutlineTextReferenceOrHyperlinkLocation`
- Meaning: Outline text reference or hyperlink location unresolved.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Set the link that the message names again.

## PS2224

- Name: `InvalidPropertyInPropertySetSkipped`
- Meaning: Invalid property in a property set skipped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the document properties and set the missing one again.

## PS2225

- Name: `TableGroupCouldNotBeConverted`
- Meaning: Table group could not be converted to a table.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Make the table again with `addTable`; its shapes are kept as a group.

## PS2226

- Name: `InvalidTextCharactersReplaced`
- Meaning: {count} characters that text cannot hold were replaced with U+FFFD.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The text holds unpaired UTF-16 surrogates, which are not characters. Correct the text in the program that wrote the file, or accept the replacement characters.

## PS2240

- Name: `ValueClampedToBinaryRange`
- Meaning: Value clamped to the binary range (levels, sizes).
- Severity: info
- Raised by: reading or writing a file

Remediation: Reduce the paragraph level or the size to the range of the format, or keep the PPTX.

## PS2241

- Name: `ShapeEffectDroppedOrApproximated`
- Meaning: Shape effect dropped or approximated.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or use an effect that the format has: a plain shadow.

## PS2242

- Name: `FillApproximated`
- Meaning: Fill approximated.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or choose a solid fill or a plain gradient.

## PS2243

- Name: `LineApproximated`
- Meaning: Line approximated.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or choose a solid line of one color.

## PS2244

- Name: `SmartArtWrittenAsShapesOrPicture`
- Meaning: SmartArt written as shapes or picture.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if the diagram has to stay editable.

## PS2245

- Name: `ChartWrittenAsPicture`
- Meaning: Chart written as picture.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if the chart has to stay editable.

## PS2246

- Name: `MediaLinkedOrReducedToPoster`
- Meaning: Media linked or reduced to poster frame.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or keep the media files beside the presentation.

## PS2247

- Name: `TransitionApproximated`
- Meaning: Transition approximated.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or choose a transition of PowerPoint 2003, such as a fade.

## PS2248

- Name: `AnimationApproximated`
- Meaning: Animation approximated.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or choose effects of PowerPoint 2003.

## PS2249

- Name: `TableStyleFlattenedIntoDirectFormatting`
- Meaning: Table style flattened into direct formatting.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do. The table looks the same, but its style cannot be changed any more.

## PS2250

- Name: `TextPropertyDroppedOrApproximated`
- Meaning: Text property dropped or approximated.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or remove the property from the text that the message names.

## PS2251

- Name: `PresetWrittenAsCustomGeometry`
- Meaning: Preset written as custom geometry.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do. The shape looks the same, but it has no yellow handles in the old format.

## PS2253

- Name: `ThreadedCommentsFlattened`
- Meaning: Threaded comments flattened.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if the replies have to stay with their comments.

## PS2254

- Name: `SectionsDropped`
- Meaning: Sections dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if the sections are needed.

## PS2255

- Name: `ImageConvertedToPNG`
- Meaning: Image converted to PNG.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do.

## PS2256

- Name: `PlaceholderTypeMappedToNearest`
- Meaning: Placeholder type mapped to nearest.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the placeholder that the message names after the conversion.

## PS2257

- Name: `HyperlinkOptionDropped`
- Meaning: Hyperlink option dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or remove the option from the link.

## PS2258

- Name: `EmbeddedFontDropped`
- Meaning: Embedded font dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or install the font on the computers that show the deck.

## PS2259

- Name: `CustomXMLPartDropped`
- Meaning: Custom XML part dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if a program reads the data.

## PS2260

- Name: `MathWrittenAsPicture`
- Meaning: Math written as picture.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if the equation has to stay editable.

## PS2261

- Name: `InkWrittenAsPicture`
- Meaning: Ink written as picture.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if the ink has to stay editable.

## PS2262

- Name: `ZoomObjectWrittenAsPicture`
- Meaning: Zoom object written as picture.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX, or replace the zoom by a link to the slide.

## PS2263

- Name: `ThreeDModelOrOtherGraphicFrame`
- Meaning: 3D model or other graphic frame written as picture.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Keep the PPTX if the model has to stay a model.

## PS2264

- Name: `RoundTripRecordsDisabled`
- Meaning: Round-trip records disabled; theme features reduced to scheme colors and fonts.
- Severity: info
- Raised by: reading or writing a file

Remediation: Leave the round-trip records on, unless the file has to be free of them.
