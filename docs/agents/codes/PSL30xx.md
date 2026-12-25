# HTML, GIF and Markdown preflight lint rules PSL3001 to PSL3006

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 30 section 12.4). The rules run only under an export profile, such as `export:pdf:pdfa-2b`, and in the `preflight` of an export request.

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSL3001

- Name: `AnimationEffectsHTML5PlayerWillPlay`
- Meaning: Animation effects the HTML5 player will play as fallbacks.
- Severity: info
- Cause: The player of a page has no form of the effect, so it plays the nearest one, mostly a fade.

Remediation: Nothing is needed when a simpler effect is fine. Otherwise choose an effect such as fade, wipe or fly with setAnimation.

## PSL3002

- Name: `TransitionsNotInSupportedSetWill`
- Meaning: Transitions not in the supported set will play as fade (HTML5, GIF, frames).
- Severity: info
- Cause: The player has no form of the transition, so it plays as a fade.

Remediation: Apply the suggested setTransition, which sets the fade that is seen anyway, or choose push, wipe, cover, split or zoom.

## PSL3003

- Name: `MediaLargerThanMaxEmbeddedBytesOrLinked`
- Meaning: Media larger than maxEmbeddedBytes or linked from the web will be missing from an offline single-file page.
- Severity: warning
- Cause: The media file is on the web, or greater than a page embeds, so the page alone does not play it.

Remediation: Write the media as files next to the page (Media.Files of the export options), or raise MaxEmbeddedBytes. Embed linked media with replaceMedia.

## PSL3004

- Name: `MarkdownFlavorCannotExpressConstructsDeck`
- Meaning: The Markdown flavor cannot express constructs the deck uses (tables, strikethrough, math, superscript).
- Severity: info
- Cause: The flavor of the Markdown file has no syntax for something in the slides, so a simpler form or HTML takes its place.

Remediation: Choose the flavor github, which has tables, strikethrough and math, or accept the simpler form.

## PSL3005

- Name: `EstimatedGIFSizeOrFrameCount`
- Meaning: Estimated GIF size or frame count exceeds 25 MB or 3,000 frames.
- Severity: warning
- Cause: The film has so many frames or pixels that mail programs and browsers have trouble with it.

Remediation: Export fewer slides, a smaller frame size or a lower frame rate, or leave out the animations of shapes.

## PSL3006

- Name: `TextInFontsExcludedFromEmbedding`
- Meaning: Text in fonts excluded from embedding or not embeddable will use browser fallback fonts or outlines.
- Severity: info
- Cause: The page does not have the font: the options exclude it, or its license forbids embedding.

Remediation: Give the text an embeddable font with formatText, or take the family off the excluded ones. Otherwise readers see a font of their system or outlines.
