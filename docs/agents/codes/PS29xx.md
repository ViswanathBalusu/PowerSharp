# SVG and EMF export diagnostics PS2901 to PS2915

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 29 section 12.3).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PS2901

- Name: `PresentationChangedDuringExport`
- Meaning: The presentation changed during export.
- Severity: error
- Cause: Something changed the presentation while the export read it.

Remediation: Finish the changes first, or export a copy, and start the export again.

## PS2902

- Name: `CallbackIDCollidedAndWasSuffixed`
- Meaning: Callback ID collided and was suffixed.
- Severity: warning
- Cause: A callback gave an ID that another element of the file has already.

Remediation: Give every shape an ID of its own in the callback. Links to the ID in the message lead to the first element.

## PS2903

- Name: `CharactersNotAllowedInXMLRemoved2`
- Meaning: Characters not allowed in XML removed.
- Severity: info
- Cause: A text or a name has control characters, which XML cannot hold.

Remediation: Nothing is needed. Remove the control characters from the text with setText.

## PS2904

- Name: `EffectsDropped`
- Meaning: Effects dropped (Effects = Drop).
- Severity: info
- Cause: The options leave out all effects, and the slides have some.

Remediation: Set the option for effects to filters or images when shadows, glows and soft edges have to be seen.

## PS2905

- Name: `RasterIslandResolutionReducedToPixel3`
- Meaning: Raster-island resolution reduced to the pixel limit.
- Severity: info
- Cause: A part that becomes an image would have more pixels than the limit at the wanted resolution.

Remediation: Nothing is needed. For more detail, make the effect or the blended shape smaller, or raise the pixel limit of the export.

## PS2906

- Name: `TextWrittenAsOutlinesByHybrid`
- Meaning: Text written as outlines by the hybrid rule.
- Severity: info
- Cause: A browser would not show the glyphs of the layout from the characters.

Remediation: Nothing is needed: the look is exact, and an invisible text over the outlines keeps them searchable.

## PS2907

- Name: `LinkWithForbiddenSchemeDropped3`
- Meaning: Link with a forbidden scheme dropped.
- Severity: warning
- Cause: A hyperlink has a scheme that can run code, such as javascript.

Remediation: Remove the link or give it an https address with setHyperlink.

## PS2908

- Name: `SlideLinkOrNavigationActionDropped`
- Meaning: Slide link or navigation action dropped in a single-slide export.
- Severity: info
- Cause: A file with one slide has no place for a link to another slide or for next and previous.

Remediation: Export the whole deck, whose files link to each other, or remove the link with setHyperlink.

## PS2909

- Name: `FormattingCallbackThrew`
- Meaning: A formatting callback threw.
- Severity: error
- Cause: The callback of the program that exports has a mistake, so its shape is written without its changes.

Remediation: Correct the callback: the exception with its type and message is in the diagnostic.

## PS2910

- Name: `EventHandlersDroppedBecauseAllowEventAttributes`
- Meaning: Event handlers dropped because AllowEventAttributes is off.
- Severity: warning
- Cause: A callback sets event handlers, which are code, and the options do not allow them.

Remediation: Set AllowEventAttributes only for files that no stranger can write to, or leave the handlers out.

## PS2911

- Name: `FontMayNotBeEmbedded3`
- Meaning: Font may not be embedded; its text written as outlines.
- Severity: info
- Cause: The license bits of a font forbid embedding.

Remediation: Nothing is needed for the look. Give the text an embeddable font with formatText to keep it as text.

## PS2912

- Name: `EMFGlyphModeFellBack`
- Meaning: EMF glyph mode fell back to outlines.
- Severity: info
- Cause: A font cannot be named in an EMF file so that the same glyphs are drawn.

Remediation: Nothing is needed for the look. Leave the text mode at outlines when the file goes to other computers.

## PS2913

- Name: `SelectionProducesNoPages3`
- Meaning: The selection produces no pages.
- Severity: error
- Cause: Every selected slide is hidden, or the presentation has no slide.

Remediation: Select slides that are not hidden, or set IncludeHidden on the page selection.

## PS2914

- Name: `MediaNotEmbedded3`
- Meaning: Media not embedded; poster frames drawn.
- Severity: info
- Cause: The file has pictures in the place of audio and video.

Remediation: Nothing is needed. Deliver the media files on their own, or export to HTML, which plays them.

## PS2915

- Name: `OutputExceededResourceLimitsMaxExportBytes`
- Meaning: Output exceeded ResourceLimits.MaxExportBytes (default 256 MiB per file).
- Severity: error
- Cause: One file is greater than the limits of the export allow.

Remediation: Lower the resolution of pictures, write them as files of their own, or raise MaxExportBytes for a trusted presentation.
