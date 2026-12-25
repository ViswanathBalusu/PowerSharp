# PDF export diagnostics PS2701 to PS2738

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 27 sections 10, 12.4 and 12.5).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PS2701

- Name: `OptionConflictsWithResolvedProfile`
- Meaning: Option conflicts with the resolved profile (unsupported combination, encryption with PDF/A, RC4 with PDF 2.0, …).
- Severity: error
- Cause: The options ask for something that the standard of the file does not have, such as a password with PDF/A.

Remediation: Leave out the option that the message names, or choose a standard that has it: PDF 1.7 has all of them.

## PS2702

- Name: `AutomaticAdjustmentApplied`
- Meaning: Automatic adjustment applied (setting and value named).
- Severity: info
- Cause: A standard or another option decides a setting that the options have with another value.

Remediation: Nothing is needed: the file has the value in the message. To keep the own value, choose a standard that allows it.

## PS2703

- Name: `PageSizeOutside314400`
- Meaning: Page size outside 3–14,400 pt and /UserUnit not available.
- Severity: error
- Cause: The size of the slides or of the notes page cannot be a page of the PDF version.

Remediation: Set a slide size from 3 to 14,400 points, or write PDF 1.6 or later, which has a unit for greater pages.

## PS2704

- Name: `SelectionProducesNoPages`
- Meaning: The selection produces no pages.
- Severity: error
- Cause: Every selected slide is hidden, or the presentation has no slide.

Remediation: Select slides that are not hidden, or set IncludeHidden on the page selection.

## PS2705

- Name: `ExportResourceLimitReached`
- Meaning: Export resource limit reached (pages, objects, buffered signing size).
- Severity: error
- Cause: The file would have more pages, objects or bytes than the limits of the export allow.

Remediation: Export fewer slides, or raise the limit that the message names if the presentation comes from a source that you trust.

## PS2706

- Name: `ValueClampedToImplementationLimit`
- Meaning: Value clamped to an implementation limit.
- Severity: warning
- Cause: A number of the presentation is greater than PDF viewers read.

Remediation: Check the slide in the message: a shape far outside the slide or a font of thousands of points is the usual cause.

## PS2707

- Name: `NestingLimitReached`
- Meaning: Nesting limit reached; subtree rasterized.
- Severity: warning
- Cause: Groups, layers or pictures are nested deeper than PDF viewers can draw.

Remediation: Nothing is needed for the look. For sharp output, ungroup the deepest groups of the slide with ungroup.

## PS2708

- Name: `DisplayListResourceMissingOrInvalid`
- Meaning: Display-list resource missing or invalid; command skipped.
- Severity: warning
- Cause: A drawing command refers to a picture or paint that could not be made.

Remediation: Compare the page with the slide. Replace the picture that the message names when it is damaged.

## PS2709

- Name: `InvalidEmbeddedICCProfileDropped`
- Meaning: Invalid embedded ICC profile dropped.
- Severity: warning
- Cause: A picture has a color profile that is not a valid ICC profile, so its colors are taken as sRGB.

Remediation: Save the picture again with a valid color profile, or without one, and replace it in the slide.

## PS2710

- Name: `RasterIslandResolutionReducedToPixel`
- Meaning: Raster island resolution reduced to the pixel limit.
- Severity: info
- Cause: A part that becomes an image would have more pixels than the limit at the wanted resolution.

Remediation: Nothing is needed. For more detail, make the effect or the blended shape smaller, or raise the pixel limit of the export.

## PS2711

- Name: `GradientRepetitionLimitReached`
- Meaning: Gradient repetition limit reached; fill rasterized.
- Severity: info
- Cause: A gradient repeats so often in its shape that single steps would fill the file.

Remediation: Nothing is needed for the look. For sharp output, give the gradient a longer path or fewer repetitions.

## PS2712

- Name: `PatternTileTooSmallOrToo`
- Meaning: Pattern tile too small or too many tiles; fill rasterized.
- Severity: info
- Cause: A pattern or picture tile is below a pixel, or there would be very many of them.

Remediation: Nothing is needed for the look. For sharp output, give the tile a greater scale.

## PS2713

- Name: `JPEGVariantCannotPassThrough`
- Meaning: JPEG variant cannot pass through; re-encoded.
- Severity: info
- Cause: The JPEG file has a form that PDF does not allow, such as arithmetic coding.

Remediation: Nothing is needed. To avoid a second loss of quality, save the picture as a baseline JPEG or as PNG.

## PS2714

- Name: `ColorKeyMaskIgnoredForImage`
- Meaning: Color-key mask ignored for an image with alpha.
- Severity: info
- Cause: A picture has both an alpha channel and a transparent color, and only one can be a mask.

Remediation: Nothing is needed when the picture looks right. Otherwise remove the transparent color of the picture.

## PS2715

- Name: `ImageBelowOnePixelAtTarget`
- Meaning: Image below one pixel at target size skipped.
- Severity: info
- Cause: A picture is so small on the slide that it has no pixel at the resolution of the file.

Remediation: Nothing is needed. Delete the picture with deleteElement if it is a leftover.

## PS2716

- Name: `ImageAbovePixelLimitDownsampled`
- Meaning: Image above the pixel limit downsampled.
- Severity: warning
- Cause: A picture has more pixels than the limit for one image.

Remediation: Nothing is needed for screens. For large prints, raise the pixel limit of the export.

## PS2717

- Name: `FontMayNotBeEmbedded`
- Meaning: Font may not be embedded and Restricted = Error.
- Severity: error
- Cause: The license bits of a font forbid embedding, and the options make this an error.

Remediation: Set the option for restricted fonts to outlines or images, or give the text another font with formatText.

## PS2718

- Name: `SubsettingFailed`
- Meaning: Subsetting failed; font embedded in full.
- Severity: warning
- Cause: The font has a table that could not be cut down to the used glyphs.

Remediation: Nothing is needed; the file is greater. A newer version of the font often helps.

## PS2719

- Name: `FontProgramUnreadable`
- Meaning: Font program unreadable; text drawn as outlines.
- Severity: warning
- Cause: A font file is damaged or has a form that cannot be embedded.

Remediation: Install a complete version of the font, or give the text another font with formatText. The outlines look right but cannot be searched.

## PS2720

- Name: `LinkWithForbiddenSchemeDropped`
- Meaning: Link with a forbidden scheme dropped.
- Severity: warning
- Cause: A hyperlink has a scheme that can run code, such as javascript.

Remediation: Remove the link or give it an https address with setHyperlink.

## PS2721

- Name: `LinkToSlide`
- Meaning: Link to a slide that is not exported dropped.
- Severity: info
- Cause: A hyperlink leads to a slide that is hidden or not selected.

Remediation: Export the target too, show it with setSlideHidden, or remove the link with setHyperlink.

## PS2722

- Name: `EndShowActionHasNoPDF`
- Meaning: End-show action has no PDF equivalent; dropped.
- Severity: info
- Cause: A shape ends the show when it is clicked, and a PDF viewer has no such action.

Remediation: Nothing is needed. Remove the action with setHyperlink if the button has no other use in the file.

## PS2723

- Name: `LinkRegionWithZeroAreaDropped`
- Meaning: Link region with zero area dropped.
- Severity: info
- Cause: The shape or text with the link has no width or no height.

Remediation: Give the shape a size with setBounds, or remove the link.

## PS2724

- Name: `DocumentLanguageUnknownForProfile`
- Meaning: Document language unknown for a profile that requires it.
- Severity: error
- Cause: An accessible file names the language of its text, and neither the options nor the presentation have one.

Remediation: Set the language in the metadata options, or give the presentation one with setProperties.

## PS2725

- Name: `CharactersNotAllowedInXMLRemoved`
- Meaning: Characters not allowed in XML removed from metadata.
- Severity: info
- Cause: A title, author or keyword has control characters, which XML cannot hold.

Remediation: Nothing is needed. Set the property again without control characters with setProperties.

## PS2726

- Name: `ExtensionAddedContentProfileForbids`
- Meaning: Extension added content the profile forbids.
- Severity: error
- Cause: An extension of the export wrote something that the standard of the file does not allow.

Remediation: Turn the extension off for this standard, or choose a standard that allows what the message names.

## PS2727

- Name: `FormulaHasNoMathML`
- Meaning: Formula has no MathML; alternate text only.
- Severity: info
- Cause: A formula has a construct that could not become MathML, so readers get only its alternative text.

Remediation: Give the shape of the formula a description with setAltText that says the formula in words.

## PS2728

- Name: `FigureOrFormulaWithoutAlternateText`
- Meaning: Figure or formula without alternate text under an accessibility profile.
- Severity: error
- Cause: A picture, chart or formula has neither a description nor the mark that it is decoration.

Remediation: Describe the element in the message with setAltText, or mark it as decorative.

## PS2729

- Name: `HeadingLevelsSkipUnderPDFUA`
- Meaning: Heading levels skip under PDF/UA.
- Severity: error
- Cause: The outline of the text goes from one heading level to one that is more than one deeper.

Remediation: Give the slides titles, or let the export repair the levels, so that the headings go down one level at a time.

## PS2730

- Name: `UntaggedContentWrappedAsArtifact`
- Meaning: Untagged content wrapped as an artifact.
- Severity: warning
- Cause: A part of the page belongs to no element of the structure, so assistive technology skips it.

Remediation: Check that the part in the message is decoration. If it has content, give it alternative text with setAltText.

## PS2731

- Name: `PasswordContainsCharactersAlgorithmCannotEncode`
- Meaning: Password contains characters the algorithm cannot encode.
- Severity: error
- Cause: The password has characters that the encryption of the file cannot represent.

Remediation: Use a password without control characters, and for the old RC4 encryption only Latin letters, digits and signs.

## PS2732

- Name: `OwnerPasswordEqualsUserPassword`
- Meaning: Owner password equals user password; permissions not enforceable.
- Severity: warning
- Cause: Who opens the file with the user password also has the rights of the owner.

Remediation: Set an owner password that is not the same as the user password.

## PS2733

- Name: `PermissionFlagsIgnoredByRevision2`
- Meaning: Permission flags ignored by revision 2.
- Severity: info
- Cause: The oldest encryption has fewer permissions than the options name.

Remediation: Choose AES encryption with 256 bits, which has all of the permissions.

## PS2734

- Name: `HighQualityPrintPermissionWithoutPrint`
- Meaning: High-quality print permission without print permission.
- Severity: warning
- Cause: The options allow high quality printing and forbid printing.

Remediation: Allow printing too, or remove the permission for high quality printing.

## PS2735

- Name: `EncryptionNotAvailableOnThisPlatform`
- Meaning: Encryption not available on this platform.
- Severity: error
- Cause: The platform, such as a browser, has no AES.

Remediation: Export without a password and encrypt the file elsewhere, or run the export on another platform.

## PS2736

- Name: `Weak`
- Meaning: Weak (RC4) encryption requested.
- Severity: warning
- Cause: The options ask for RC4, which can be broken.

Remediation: Choose AES encryption with 256 bits unless an old viewer has to open the file.

## PS2737

- Name: `MediaNotEmbedded`
- Meaning: Media not embedded; poster frames drawn.
- Severity: info
- Cause: The file has pictures in the place of audio and video.

Remediation: Nothing is needed. Deliver the media files on their own, or export to HTML, which plays them.

## PS2738

- Name: `SignatureDoesNotFitReservedSpace`
- Meaning: Signature does not fit the reserved space (required size given).
- Severity: error
- Cause: The signature with its certificates is greater than the place that was kept for it.

Remediation: Reserve at least the size that the message names in the signature options.
