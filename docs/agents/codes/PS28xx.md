# XPS export diagnostics PS2801 to PS2811

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 28 section 12.3).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PS2801

- Name: `SelectionProducesNoPages2`
- Meaning: The selection produces no pages.
- Severity: error
- Cause: Every selected slide is hidden, or the presentation has no slide.

Remediation: Select slides that are not hidden, or set IncludeHidden on the page selection.

## PS2802

- Name: `RasterIslandResolutionReducedToPixel2`
- Meaning: Raster-island resolution reduced to the pixel limit.
- Severity: info
- Cause: A part that becomes an image would have more pixels than the limit at the wanted resolution.

Remediation: Nothing is needed. For more detail, make the effect or the blended shape smaller, or raise the pixel limit of the export.

## PS2803

- Name: `FontMayNotBeEmbedded2`
- Meaning: Font may not be embedded and Restricted = Error.
- Severity: error
- Cause: The license bits of a font forbid embedding, and the options make this an error.

Remediation: Set the option for restricted fonts to outlines or images, or give the text another font with formatText.

## PS2804

- Name: `LinkWithForbiddenSchemeDropped2`
- Meaning: Link with a forbidden scheme dropped.
- Severity: warning
- Cause: A hyperlink has a scheme that can run code, such as javascript.

Remediation: Remove the link or give it an https address with setHyperlink.

## PS2805

- Name: `LinkToEndShowAction`
- Meaning: Link to an end-show action or an unexported slide dropped.
- Severity: info
- Cause: A hyperlink ends the show, or leads to a slide that is hidden or not selected.

Remediation: Export the target too, show it with setSlideHidden, or remove the link with setHyperlink.

## PS2806

- Name: `PathExtensionDoesNotMatchExplicit`
- Meaning: Path extension does not match the explicit variant.
- Severity: warning
- Cause: The options name one variant of XPS, and the file name has the extension of the other.

Remediation: Use .xps for the variant of Microsoft and .oxps for OpenXPS, or leave the variant to the extension.

## PS2807

- Name: `RadialGradientWithFocalRadius`
- Meaning: Radial gradient with focal radius or outside focal point rasterized.
- Severity: info
- Cause: XPS has radial gradients only with their focal point inside the circle and without a focal radius.

Remediation: Nothing is needed for the look: the fill is an image. For sharp output, use a gradient whose focus is in the shape.

## PS2808

- Name: `LuminosityMaskRasterized`
- Meaning: Luminosity mask rasterized.
- Severity: info
- Cause: XPS has masks only from the opacity of a brush, and this mask is the lightness of a drawing.

Remediation: Nothing is needed for the look: the part is an image. Export to PDF, which has such masks, for sharp output.

## PS2809

- Name: `MediaNotEmbedded2`
- Meaning: Media not embedded; poster frames drawn.
- Severity: info
- Cause: The file has pictures in the place of audio and video.

Remediation: Nothing is needed. Deliver the media files on their own, or export to HTML, which plays them.

## PS2810

- Name: `SubsettingFailed2`
- Meaning: Subsetting failed; font embedded in full.
- Severity: warning
- Cause: The font has a table that could not be cut down to the used glyphs.

Remediation: Nothing is needed; the file is greater. A newer version of the font often helps.

## PS2811

- Name: `XpsFeatureNotWritten`
- Meaning: The XPS option {option} is not written by this version.
- Severity: info
- Cause: An option asks for a part of the package that the variant does not have.

Remediation: Set DocumentOutline to false and Thumbnail to null to say that the package needs neither.
