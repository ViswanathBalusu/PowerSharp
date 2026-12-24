# OpenDocument diagnostic codes PS2301 to PS2366

The diagnostics of loading and saving ODP, OTP and FODP files (spec 23 section 8.2). PS2301 to PS2339 come from a load, except PS2334, which comes from a save; the codes from PS2340 on name what a save cannot write as it is. The losses are also in the conversion report, which `PptConversion.Preview` gives before anything is written. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS2301

- Name: `MimetypeEntryMisplacedCompressedOrMissing`
- Meaning: Mimetype entry misplaced, compressed or missing.
- Severity: warning
- Raised by: reading a file
- Example: The first entry of the ZIP package is `content.xml` and not `mimetype`.

Remediation: Nothing to do for this deck: the format was found from the manifest and the content, and the next save writes the entry first and uncompressed. Correct the program that wrote the file.

## PS2302

- Name: `ManifestMissing`
- Meaning: Manifest missing; reconstructed.
- Severity: warning
- Raised by: reading a file
- Example: The package has no `META-INF/manifest.xml`.

Remediation: Compare the slides and pictures with the source, because the media types were taken from the file names. The next save writes a complete manifest.

## PS2303

- Name: `ManifestAndZIPEntriesDisagree`
- Meaning: Manifest and ZIP entries disagree.
- Severity: warning
- Raised by: reading a file
- Example: The manifest lists `Pictures/1.png`, and the package has no such entry.

Remediation: Look for missing pictures or media; a file that the package does not have cannot be recovered. The next save writes a manifest that agrees with the entries.

## PS2304

- Name: `NewerODFVersionReadBestEffort`
- Meaning: Newer ODF version read best effort.
- Severity: warning
- Raised by: reading a file
- Example: `office:version="1.5"` in `content.xml`.

Remediation: Compare the slides with the source. If something is missing, save the file as ODF 1.3 or 1.4 in the program it came from and load that.

## PS2305

- Name: `ForeignOrUnmappedContentPreserved`
- Meaning: Foreign or unmapped content preserved.
- Severity: info
- Raised by: reading or writing a file
- Example: An element of another producer's namespace inside a page, or a LibreOffice extension that a save with `OdfExtensions.None` leaves out.

Remediation: On load nothing is lost: the content is kept for a save to an OpenDocument format. On save, choose the extensions or the ODF version that the message names if the content is needed.

## PS2306

- Name: `UnresolvedOrDuplicateReference`
- Meaning: Unresolved or duplicate reference (style, page, ID).
- Severity: warning
- Raised by: reading a file
- Example: A shape names the style `gr7`, and the document has no such style.

Remediation: Compare the element of the message with the source: the reference was ignored, or the first of two elements with the same name was used. Correct the program that wrote the file.

## PS2307

- Name: `StyleInheritanceCycle`
- Meaning: Style inheritance cycle.
- Severity: warning
- Raised by: reading a file
- Example: The style `A` has the parent `B`, and `B` has the parent `A`.

Remediation: Check the formatting of the shapes that use the style; the chain was cut where it came back to its start. Correct the parent styles in the source.

## PS2308

- Name: `InvalidAttributeValueIgnored`
- Meaning: Invalid attribute value ignored.
- Severity: warning
- Raised by: reading a file
- Example: `svg:width="wide"` on a frame.

Remediation: The default of the attribute was used. Check the element that the message names, set the value there if it matters, and correct the program that wrote the file.

## PS2309

- Name: `UnknownMasterPage`
- Meaning: Unknown master page; first master used.
- Severity: warning
- Raised by: reading a file
- Example: `draw:master-page-name="Title"` and no master page of that name.

Remediation: The slide got the first master. Give it the layout it should have, for example with `setSlideLayout`.

## PS2310

- Name: `LayoutSynthesizedFromPresentationPageLayout`
- Meaning: Layout synthesized from a presentation page layout.
- Severity: info
- Raised by: reading a file
- Example: A page uses the presentation page layout `AL1T0` with a title and an outline.

Remediation: Nothing to do: the layout was made so that the slide has one, as every slide of the model must. Rename it if it is to be used for new slides.

## PS2311

- Name: `PlaceholderCouldNotBeMatched`
- Meaning: Placeholder could not be matched to a layout placeholder.
- Severity: warning
- Raised by: reading a file
- Example: A third outline on a page whose layout has two.

Remediation: The shape keeps its own position and text and does not follow the layout. Give the slide a layout with enough placeholders if it should.

## PS2312

- Name: `InvalidEnhancedGeometryFormula`
- Meaning: Invalid enhanced-geometry formula.
- Severity: warning
- Raised by: reading a file
- Example: `draw:formula="?f0 +"` in the equations of a custom shape.

Remediation: The equation counts as 0. Compare the outline of the shape with the source, and replace the shape with a preset shape if it is wrong.

## PS2313

- Name: `UnknownCustomShapeType`
- Meaning: Unknown custom-shape type; path geometry used.
- Severity: info
- Raised by: reading a file
- Example: `draw:type="mso-spt999"` with a `draw:enhanced-path`.

Remediation: Nothing to do when the outline is right: it comes from the path of the file. Choose a preset shape if the shape needs adjust handles or a name that other programs know.

## PS2314

- Name: `GradientApproximatedOnLoad`
- Meaning: Gradient approximated on load.
- Severity: info
- Raised by: reading a file
- Example: A gradient with the style `square` and a border of 20%.

Remediation: Compare the fill with the source and set a gradient with your own stops where the difference matters.

## PS2315

- Name: `HatchFillApproximatedByPattern`
- Meaning: Hatch fill approximated by a pattern.
- Severity: warning
- Raised by: reading a file
- Example: `draw:fill="hatch"` with lines 2 mm apart.

Remediation: The nearest preset pattern was used, whose distance does not grow with the shape. Set another pattern or a plain fill if it looks wrong. A save to ODF writes the hatch again when the fill has not changed.

## PS2316

- Name: `LineMarkerApproximated`
- Meaning: Line marker approximated.
- Severity: info
- Raised by: reading a file
- Example: A marker with a path that is no arrow, circle, diamond or square.

Remediation: Choose the arrowhead that comes nearest, or draw the end of the line as a shape.

## PS2317

- Name: `TransformSkewDropped`
- Meaning: Transform skew dropped.
- Severity: warning
- Raised by: reading a file
- Example: `draw:transform="skewX(0.3)"` on a picture.

Remediation: The shape is drawn without the slant. Redraw it as a freeform shape, or apply the slant to the picture before it is inserted.

## PS2318

- Name: `ChartClassNotMapped`
- Meaning: Chart class not mapped; replacement image used.
- Severity: warning
- Raised by: reading a file
- Example: A chart with a class of another producer, or a chart document that cannot be read.

Remediation: The slide shows the preview picture. Rebuild the chart with `addChart` from its data if it has to be edited.

## PS2319

- Name: `EmbeddedDocumentKeptAsEmbeddedObject`
- Meaning: Embedded document kept as an embedded object.
- Severity: info
- Raised by: reading a file
- Example: A frame with a spreadsheet document in `Object 1`.

Remediation: Nothing to do: the document is kept as a file and shows its preview picture. Extract it to edit it in its own program.

## PS2320

- Name: `ReplacementImageFormatNotDecodable`
- Meaning: Replacement image format not decodable (SVM).
- Severity: info
- Raised by: reading a file
- Example: `ObjectReplacements/Object 1` is a StarView metafile.

Remediation: The object shows a placeholder. Open the file in LibreOffice, export the object as PNG or SVG, and set that as the preview picture.

## PS2321

- Name: `TimingNodeOrKeySplineDropped`
- Meaning: Timing node or key spline dropped or approximated.
- Severity: warning
- Raised by: reading a file
- Example: An `anim:animate` with a formula, or key splines that are no preset easing.

Remediation: Play the animation of the slide that the message names and set the effect again with `setAnimation` where it differs.

## PS2322

- Name: `UnknownAnimationPreset`
- Meaning: Unknown animation preset; custom effect kept.
- Severity: info
- Raised by: reading a file
- Example: `presentation:preset-id="ooo-entrance-venetian"`.

Remediation: Nothing to do when the effect plays as expected: its behaviors are kept as a custom effect. Choose a preset with `setAnimation` if other programs have to show its name.

## PS2323

- Name: `TransitionUnknownOrApproximated`
- Meaning: Transition unknown or approximated.
- Severity: warning
- Raised by: reading a file
- Example: A transition with `smil:type="snakeWipe"`.

Remediation: The nearest transition is used. Set the one you want with `setTransition`.

## PS2324

- Name: `SeveralNotesLayoutsMergedIntoOne`
- Meaning: Several notes layouts merged into one notes master.
- Severity: warning
- Raised by: reading a file
- Example: Two master pages with different notes layouts.

Remediation: A presentation has one notes master, made from the first. Check the notes pages before printing them.

## PS2325

- Name: `TextPictureOrFieldFeatureApproximated`
- Meaning: Text, picture or field feature approximated or preserved only.
- Severity: info
- Raised by: reading or writing a file
- Example: A text shadow with its own offset, the color mode `watermark` of a picture, or a chart setting that the message names.

Remediation: Compare the element with the source and set the formatting again where the difference matters. The conversion report has the feature and the element.

## PS2326

- Name: `ListLevelOrNumberingApproximated`
- Meaning: List level or numbering approximated.
- Severity: warning
- Raised by: reading a file
- Example: A numbered list with the format `10., 11., XII.` or with an eleventh level.

Remediation: Check the numbers of the list and set the numbering of the paragraphs that are wrong.

## PS2327

- Name: `TableStructureRepaired`
- Meaning: Table structure repaired.
- Severity: warning
- Raised by: reading a file
- Example: A row with three cells in a table of four columns.

Remediation: Empty cells were added so that the table is a rectangle. Check the merged cells and correct the program that wrote the file.

## PS2329

- Name: `SettingsPreservedWithoutModelEquivalent`
- Meaning: Settings preserved without a model equivalent.
- Severity: info
- Raised by: reading a file
- Example: The settings of the window and the view of LibreOffice.

Remediation: Nothing to do: the settings are written again when the deck is saved to an OpenDocument format.

## PS2330

- Name: `ThreeDScenePreserved`
- Meaning: 3D scene preserved; rendered as placeholder.
- Severity: warning
- Raised by: reading a file
- Example: A `dr3d:scene` with a cube.

Remediation: The scene is kept for a save to ODF and is drawn as an empty box. Export the object as a picture in LibreOffice and insert that if it has to be seen.

## PS2331

- Name: `CaptionOrMeasureConvertedToShapes`
- Meaning: Caption or measure converted to shapes.
- Severity: info
- Raised by: reading a file
- Example: A `draw:measure` of 5 cm.

Remediation: Nothing to do: the lines and the text are ordinary shapes. The text of a measure no longer changes with its length.

## PS2332

- Name: `ControlAppletOrFloatingFramePreserved`
- Meaning: Control, applet or floating frame preserved.
- Severity: info
- Raised by: reading a file
- Example: A `form:button` on a page.

Remediation: The control is kept for a save to an OpenDocument format and does nothing here. Replace it with a shape that has a click action if the show needs it.

## PS2334

- Name: `DocumentSignaturesRemovedBecauseContentChanged`
- Meaning: Document signatures removed because content changed.
- Severity: warning
- Raised by: writing a file
- Example: A signed deck is loaded, a title is changed, and the deck is saved.

Remediation: Sign the new file. To keep the signature, save the deck unchanged in its own format, or refuse the save with `SignatureSavePolicy.Fail`.

## PS2335

- Name: `LegacyBlowfishEncryptionRead`
- Meaning: Legacy Blowfish encryption read.
- Severity: info
- Raised by: reading a file
- Example: The manifest names `Blowfish CFB`, as OpenOffice.org 3.3 and older wrote it.

Remediation: The cipher is weak. Save the deck again: PowerSharp encrypts with AES-256.

## PS2336

- Name: `UnsupportedEncryptionAlgorithm`
- Meaning: Unsupported encryption algorithm.
- Severity: error
- Raised by: reading a file
- Example: The session key of the file is wrapped with OpenPGP.

Remediation: Open the file in the program that wrote it and save it with a password (AES-256), then load that file.

## PS2337

- Name: `UnitlessAngleInterpretedByProducerRule`
- Meaning: Unitless angle interpreted by producer rule.
- Severity: info
- Raised by: reading a file
- Example: `draw:angle="900"` without a unit in a gradient.

Remediation: Nothing to do when the gradient looks right. If it does not, say what the number means with `OdpLoadOptions.UnitlessGradientAngles`.

## PS2338

- Name: `MasterPagesWithDifferentSizes`
- Meaning: Master pages with different sizes; first size used.
- Severity: warning
- Raised by: reading a file
- Example: One master page is 28 cm wide and another 25.4 cm.

Remediation: A presentation has one slide size. Check the slides of the other size for shapes that stand out of the slide, or split the deck.

## PS2339

- Name: `PathStretchPointsApproximated`
- Meaning: Path stretch points approximated.
- Severity: info
- Raised by: reading a file
- Example: `draw:path-stretchpoint-x` on a custom shape.

Remediation: Compare the shape with the source when it is much wider or higher than its view box, and use a preset shape if its corners are distorted.

## PS2340

- Name: `ThemeColorsAndFontsResolved`
- Meaning: Theme colors and fonts resolved to fixed values.
- Severity: info
- Raised by: writing a file
- Example: A shape filled with the theme color Accent 1.

Remediation: Nothing to do: the colors and fonts look the same. A theme that is changed later does not reach the saved file, so keep the PPTX as the source.

## PS2341

- Name: `LayoutsWrittenAsMasterPages`
- Meaning: Layouts written as master pages.
- Severity: info
- Raised by: writing a file
- Example: A master with four layouts that slides use.

Remediation: Nothing to do: OpenDocument has no layouts, so each pair of master and layout is a master page. With `OdfExtensions.PowerSharpRoundTrip` PowerSharp reads the layouts back.

## PS2342

- Name: `EffectDroppedOrApproximated`
- Meaning: Effect dropped or approximated.
- Severity: warning
- Raised by: writing a file
- Example: A reflection on a picture, or a glow in a file without LibreOffice extensions.

Remediation: Accept the loss, or show the effect as part of a picture. Glow, soft edges and blur are kept with `OdfExtensions.LibreOffice`.

## PS2343

- Name: `GradientApproximatedOnSave`
- Meaning: Gradient approximated on save.
- Severity: warning
- Raised by: writing a file
- Example: A gradient with five stops along a path.

Remediation: Use two colors and a linear, radial or rectangular gradient if the file has to look the same everywhere.

## PS2344

- Name: `PresetPatternWrittenAsBitmapFill`
- Meaning: Preset pattern written as bitmap fill.
- Severity: info
- Raised by: writing a file
- Example: The pattern fill `Weave` in blue and white.

Remediation: Nothing to do: the pattern looks the same. It is a picture in the saved file, so its colors can no longer be changed there.

## PS2345

- Name: `LineApproximated2`
- Meaning: Line approximated.
- Severity: warning
- Raised by: writing a file
- Example: A compound line, or an outline with a gradient.

Remediation: Use a simple line with one color if the exact look matters.

## PS2346

- Name: `TextFeatureApproximated`
- Meaning: Text feature approximated.
- Severity: warning
- Raised by: writing a file
- Example: Text with a gradient fill, or a tab with a decimal alignment that ODF cannot hold.

Remediation: Compare the text of the element in the report. Use a plain color and simple underlines where it has to look the same.

## PS2347

- Name: `SmartArtWrittenAsShapesOrPicture2`
- Meaning: SmartArt written as shapes or picture.
- Severity: warning
- Raised by: writing a file
- Example: A SmartArt process with five steps.

Remediation: The shapes look the same and no longer change with the text list. Keep the PPTX as the source of the diagram.

## PS2348

- Name: `ChartWrittenAsPicture2`
- Meaning: Chart written as picture.
- Severity: warning
- Raised by: writing a file
- Example: A waterfall chart.

Remediation: The picture can no longer be edited. Replace the chart with one of a type that OpenDocument has; lint rule PSL2303 suggests the operations.

## PS2349

- Name: `MathConvertedOrWrittenAsPicture`
- Meaning: Math converted or written as picture.
- Severity: warning
- Raised by: writing a file
- Example: A formula inside a paragraph.

Remediation: Check the formula in the saved file. Keep the PPTX if it has to be edited as a formula.

## PS2350

- Name: `MediaOptionsDropped`
- Meaning: Media options dropped.
- Severity: warning
- Raised by: writing a file
- Example: A video that is trimmed at its start.

Remediation: Cut the media file itself, or set the options again in the program that plays the deck.

## PS2351

- Name: `TableStyleFlattened`
- Meaning: Table style flattened.
- Severity: info
- Raised by: writing a file
- Example: A table with the style Medium Style 2 and banded rows.

Remediation: Nothing to do: the cells have the formatting of the style. Rows that are added later in another program do not follow the bands.

## PS2352

- Name: `SectionsDropped2`
- Meaning: Sections dropped.
- Severity: warning
- Raised by: writing a file
- Example: A deck with three sections.

Remediation: Write with `OdfExtensions.PowerSharpRoundTrip`, which keeps the sections for PowerSharp, or accept that the slides are one list.

## PS2353

- Name: `CommentThreadsFlattened`
- Meaning: Comment threads flattened.
- Severity: warning
- Raised by: writing a file
- Example: A comment with two replies.

Remediation: The replies are comments of their own with the names of their authors. Keep the PPTX when the discussion goes on.

## PS2354

- Name: `AnimationApproximated2`
- Meaning: Animation approximated.
- Severity: warning
- Raised by: writing a file
- Example: An emphasis effect with a bounce end.

Remediation: Play the slide in the program that will show it, and choose a simpler effect if it is wrong.

## PS2355

- Name: `TransitionApproximated2`
- Meaning: Transition approximated.
- Severity: warning
- Raised by: writing a file
- Example: The transition Morph or Vortex.

Remediation: The nearest transition, or a fade, is written. Choose a push, wipe or fade if it has to be the same everywhere.

## PS2356

- Name: `CustomXMLDropped`
- Meaning: Custom XML dropped.
- Severity: warning
- Raised by: writing a file
- Example: A deck with a custom XML part of a document management system.

Remediation: Write a package with `OdfExtensions.PowerSharpRoundTrip`, which keeps the parts for PowerSharp; a flat file has no place for them.

## PS2357

- Name: `TagsDropped`
- Meaning: Tags dropped.
- Severity: warning
- Raised by: writing a file
- Example: A shape on a layout with a tag of an add-in.

Remediation: Write a package with `OdfExtensions.PowerSharpRoundTrip`, which keeps the tags of slides, their shapes, masters and layouts in use. Tags of shapes on masters and layouts are lost.

## PS2358

- Name: `VBAProjectDropped`
- Meaning: VBA project dropped.
- Severity: warning
- Raised by: writing a file
- Example: A PPTM with a VBA project.

Remediation: OpenDocument has no VBA. Save as PPTM if the macros are needed.

## PS2359

- Name: `GraphicFrameWrittenAsPicture`
- Meaning: Graphic frame written as picture.
- Severity: warning
- Raised by: writing a file
- Example: An ink drawing or a 3D model.

Remediation: The picture can no longer be edited. Keep the PPTX as the source.

## PS2360

- Name: `PlaceholderTypeMappedToNearest2`
- Meaning: Placeholder type mapped to nearest.
- Severity: warning
- Raised by: writing a file
- Example: A placeholder for clip art.

Remediation: Nothing to do when the placeholder has content. An empty one may show another prompt in the other program.

## PS2361

- Name: `ClickActionDropped`
- Meaning: Click action dropped.
- Severity: warning
- Raised by: writing a file
- Example: A click that starts a program or a macro.

Remediation: Use a link to a slide, a file or a web address, which OpenDocument has.

## PS2362

- Name: `EmbeddedFontDropped2`
- Meaning: Embedded font dropped.
- Severity: warning
- Raised by: writing a file
- Example: An embedded font whose license does not permit embedding, or a save without `EmbedFonts`.

Remediation: Set `OdpSaveOptions.EmbedFonts` when the license permits it, or use fonts that the reader has.

## PS2363

- Name: `OOXMLSignaturesDropped`
- Meaning: OOXML signatures dropped.
- Severity: warning
- Raised by: writing a file
- Example: A PPTX with a digital signature is saved as ODP.

Remediation: Sign the new file; a signature covers one file and never a conversion of it.

## PS2364

- Name: `SensitivityLabelsKeptAsCustomProperties`
- Meaning: Sensitivity labels kept as custom properties only.
- Severity: info
- Raised by: writing a file
- Example: A deck with the label Confidential.

Remediation: The label is kept as `MSIP_Label_*` properties, which other programs may ignore. Protect the file in another way if the label did that.

## PS2365

- Name: `ChartWorkbookDropped`
- Meaning: Chart workbook dropped; values kept.
- Severity: info
- Raised by: writing a file
- Example: A chart with formulas in its workbook.

Remediation: The values of the chart are in the file; formulas, other sheets and cell formats are not. Keep the PPTX if the workbook is needed.

## PS2366

- Name: `FlipDropped`
- Meaning: Flip dropped.
- Severity: warning
- Raised by: writing a file
- Example: A picture that is flipped horizontally.

Remediation: Flip the picture file itself before it is inserted, or accept that it is shown unflipped.
