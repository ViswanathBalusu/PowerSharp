# Export preflight lint rules PSL2701 to PSL2709

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 27 sections 10, 12.4 and 12.5). The rules run only under an export profile, such as `export:pdf:pdfa-2b`, and in the `preflight` of an export request.

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSL2701

- Name: `FontUsedInDeckMay`
- Meaning: A font used in the deck may not be embedded (fsType restricted or bitmap-only); its text will be drawn as outlines or pixels.
- Severity: warning
- Cause: The license bits of a font forbid embedding, so its text becomes outlines or images, which cannot be searched in every viewer.

Remediation: Apply the suggested formatText, which uses the font of the theme. Without a suggestion the theme font cannot be embedded either: choose a font that can.

## PSL2702

- Name: `PDF1Target`
- Meaning: PDF/A-1 target: transparent content will be flattened into images.
- Severity: info
- Cause: PDF/A-1 has no transparency, and the slide has transparent fills, pictures or effects.

Remediation: Export with the compliance pdfa-2b, which keeps transparency, or give the shapes opaque colors with setFill.

## PSL2703

- Name: `HyperlinkTargetsSlideThatIsHidden`
- Meaning: Hyperlink targets a slide that is hidden or not selected, so the link will be dropped.
- Severity: warning
- Cause: A link leads to a slide that is hidden or not in the selection.

Remediation: Apply the suggested operation: setSlideHidden shows the target, and setHyperlink without a target removes the link. Selecting the target too also clears it.

## PSL2704

- Name: `HyperlinkUsesJavascriptVbscript`
- Meaning: Hyperlink uses javascript:, vbscript: or data: and will be dropped.
- Severity: warning
- Cause: A link has a scheme that can run code, which no exporter writes.

Remediation: Apply the suggested setHyperlink, which removes the link, or give it an https address.

## PSL2705

- Name: `PictureResolutionAtPlacedSizeExceeds`
- Meaning: Picture resolution at placed size exceeds 1.1 × sufficientResolution; reports the estimated saving.
- Severity: info
- Cause: A picture is much finer than the file keeps at its size on the slide.

Remediation: Nothing is needed: the export makes the picture smaller. Set images.sufficientResolution higher when the file is for large prints.

## PSL2706

- Name: `AccessibilityProfileWithoutDocumentLanguage`
- Meaning: Accessibility profile without a document language.
- Severity: error
- Cause: The compliance is an accessible one, and the deck has no language.

Remediation: Apply the suggested setProperties, or set pdf.metadata.language in the request.

## PSL2707

- Name: `AccessibilityProfileWithoutDocumentTitleProperty`
- Meaning: Accessibility profile without a document title property.
- Severity: error
- Cause: The compliance is an accessible one, and the deck has no title.

Remediation: Apply the suggested setProperties, or set pdf.metadata.title in the request.

## PSL2708

- Name: `OLEObjectsPresentEmbeddingRequested`
- Meaning: OLE objects present, embedding requested, and the profile forbids embedded files.
- Severity: info
- Cause: The request embeds the data of OLE objects, and the compliance forbids embedded files.

Remediation: Use the compliance pdfa-3b or pdfa-4f, which allow embedded files, or leave out attachments.embedOleData.

## PSL2709

- Name: `AudioOrVideoPresent`
- Meaning: Audio or video present; the PDF will show poster frames only.
- Severity: info
- Cause: The slides have audio or video, and the file has only their pictures.

Remediation: Nothing is needed when the pictures are enough. Export to html or html5 for pages that play the media.
