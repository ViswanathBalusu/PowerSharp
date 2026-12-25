# Conformance notes: pictures

[MS-OI29500] says where Office reads or writes ECMA-376 in its own way. This page lists the notes that concern `p:pic`, `a:blip` and image relationships, and what PowerSharp does with each (SR-IMG-009, TR-IMG-024).

Source: [MS-OI29500] revision 25.0 (2026-08-18), read on Microsoft Learn (`https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/<page>`). A note is named as in chapter 04 of the specification: the section 2.1.N and the letter in it. The notes are paraphrased.

The fixture of a note is the entry with its number in `tests/PowerSharp.Conformance/Pictures/Oi29500PictureTests.cs`. Each one is read without a diagnostic and written again without a semantic difference (default values may be left out).

## Image parts and relationships

| Note | About | What Office does | Reader | Writer | Page |
|---|---|---|---|---|---|
| 2.1.33(a) | Image Part, 15.2.14 | Also takes `image/emf`. | EMF is an image format of the model; also with the content type `image/x-emf` that PowerPoint writes. | The part and its content type are kept. | `bc8ed1a0-5141-4dbc-bc98-d7bb41712df8` |
| 2.1.33(b) | Image Part | Also takes EMF+ (`image/emf+`). | EMF+ is read as EMF; the records in the comments are drawn. | As above. | `bc8ed1a0-5141-4dbc-bc98-d7bb41712df8` |
| 2.1.33(c) | Image Part | Also takes `image/wmf`. | WMF is an image format of the model; also with `image/x-wmf`. | As above. | `bc8ed1a0-5141-4dbc-bc98-d7bb41712df8` |

No note is about the relationships themselves.

## The picture and its fill

| Note | About | What Office does | Reader | Writer | Page |
|---|---|---|---|---|---|
| 2.1.1213(a) | `a:picLocks` | The shared lock attributes hold for pictures, not only for connectors as their text says. | All are in `PictureLocks`. | Those that were declared. | `57e0125f-9798-47ef-bc6e-53ffae4f6c28` |
| 2.1.1213(b) | `a:picLocks` | Ignores `noRot`, `noEditPoints`, `noChangeArrowheads` and `noChangeShapeType` on a picture; PowerPoint also `noAdjustHandles`. | In `PictureLocks`, because another program may heed them. | Those that were declared. | `57e0125f-9798-47ef-bc6e-53ffae4f6c28` |
| 2.1.1284(a) | Shapes and fills, 20.1.8 | Names the defaults that the schema leaves out. A picture fill without `a:tile` and `a:stretch` is tiled from the top left, at 100 percent, without a flip or offset. | The absent mode is `null` in the model and drawn like these tiles. | Nothing is written for an absent mode. | `c0c046ec-a61d-405d-88fe-74d8487a37d7` |
| 2.1.1288(a) | `a:blipFill` | It fills any object, not only a picture. | A fill of shapes, text, table cells and backgrounds. | The same. | `1cc844f4-520f-48d5-8ceb-74e15342ab24` |
| 2.1.1307(a) | `a:srcRect` | A negative value adds room only when the picture is not tiled. | The value is in the model; tiles are drawn without gaps, a stretched picture with room around it. | The value is kept. | `842903c3-c1f0-4571-8bcf-1b28677dea13` |
| 2.1.1317(a) | `ST_BlipCompression` | Does not implement `hqprint`. | `BlipCompression.HighQualityPrint`; no value of `cstate` changes how a picture is drawn. | The value is kept. PowerSharp does not choose it itself. | `f0051832-d96a-4fb7-a4b7-b721e72abfe5` |
| 2.1.1601(a) | `@dpi` of `blipFill` | Does not support it. Notes 2.1.1120 and 2.1.1288 refer to this one for `p:blipFill` and `a:blipFill`. | `PictureFill.Dpi`; the drawing ignores it. | The value is kept. | `03294928-20b4-4cdd-9ecd-ac4d63dc4674` |

## Effects of the blip

The formulas are those of chapter 10, section 6.14, measured in PowerPoint. Where PowerPoint does not do what the note says, the measurement counts.

| Note | About | What Office does | Reader and drawing | Writer | Page |
|---|---|---|---|---|---|
| 2.1.1285(a) | `a:alphaInv` | With a color, every pixel takes the color and the inverse alpha; without one only the alpha changes. | The same. | The effect as it was. | `88c6f94c-0165-4e82-8f96-3694069f6361` |
| 2.1.1286(a) | `a:alphaMod` | Multiplies the alpha by that of another effect, not by a fixed percentage. | The container is kept as an effect of the model. | The effect as it was. | `afb64210-f4af-4f60-8f94-b2c51fd1bda7` |
| 2.1.1287(a) | `a:alphaModFix` | Takes an amount modulo 100 percent, where the standard limits it to 100. | **Differs from the note:** an amount above 100 percent changes nothing, as measured (chapter 10, FR-FMT-156). | The amount as it was. | `1c2204d5-0c72-40ca-a3c4-89b803883e90` |
| 2.1.1289(a) | `a:blur` | A blur of the blip stays inside the object, also with `grow`. | **Differs from the note:** with `grow` the picture is drawn beyond the frame by the radius (chapter 10, FR-FMT-159). PowerPoint 2019 drew such a picture not at all. | The effect as it was. | `9847db85-c8ee-40f0-8c7e-cdca7563544b` |
| 2.1.1289(b) | `a:blur` | Counts the radius in pixels of the target, not of the picture. | The radius is a length on the slide; without `grow` the blur stays in the frame. | The effect as it was. | `9847db85-c8ee-40f0-8c7e-cdca7563544b` |
| 2.1.1290(a) | `a:clrChange` | With `useA` the alpha takes part in the match and is replaced; without it no alpha changes. | The same. | The effect as it was. | `5860f816-13d3-4a83-9e63-bcd1e0808404` |
| 2.1.1293(a) | `a:duotone` | Interpolates by the luminance of the pixel. | The same. | The effect as it was. | `c4fb5e6e-431f-4152-91d2-3b48831d77af` |
| 2.1.1299(a) | `a:hsl` | Changes hue, saturation and luminance by the given amounts. | The hue turns by the angle. | The effect as it was. | `d5976d9d-9727-403c-8c48-3560f8a6f016` |
| 2.1.1299(b) | `a:hsl` | Multiplies by the percentages. | Multiplies. As measured, `sat` scales the lightness and `lum` the saturation. | The effect as it was. | `d5976d9d-9727-403c-8c48-3560f8a6f016` |
| 2.1.1301(a) | `a:lum` | Positive brightness moves to white, negative to black; positive contrast spreads the colors, negative brings them together. | The same. | The effect as it was. | `52c3867f-20ad-47b1-b0c9-88082bf94676` |

## Elements without a note

The document has no entry for `p:pic`, `p:nvPicPr`, `p:cNvPicPr`, `a:blip`, `a:stretch`, `a:fillRect` (as a child of `a:stretch`), `a:tile`, `a:alphaBiLevel`, `a:alphaCeiling`, `a:alphaFloor`, `a:alphaRepl`, `a:biLevel`, `a:clrRepl`, `a:fillOverlay`, `a:grayscl` and `a:tint`. For those the standard is the only source. The notes on pictures in documents and workbooks (2.1.1348, 2.1.1358, 2.1.1368 and 2.1.1607) do not concern presentations.
