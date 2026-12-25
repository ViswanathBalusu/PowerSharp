# HTML, GIF, Markdown and XAML export diagnostics PS3001 to PS3022

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 30 section 12.4).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PS3001

- Name: `PresentationChangedDuringExport2`
- Meaning: The presentation changed during export.
- Severity: error
- Cause: Something changed the presentation while the export read it.

Remediation: Finish the changes first, or export a copy, and start the export again.

## PS3002

- Name: `URLWithForbiddenSchemeDropped`
- Meaning: URL with a forbidden scheme dropped.
- Severity: warning
- Cause: An address has a scheme that can run code, such as javascript.

Remediation: Remove the link or give it an https address with setHyperlink.

## PS3003

- Name: `CustomCSSSanitized`
- Meaning: Custom CSS was dropped as a whole because it has a construct that can load a resource, run script or end the style element.
- Severity: warning
- Cause: The style sheet of the options could load a file, run a script or leave its element.

Remediation: Remove imports, addresses and closing tags from the custom CSS. Give fonts and pictures to the export as options instead.

## PS3004

- Name: `HookLeftElementsOpen`
- Meaning: A hook left elements open; they were closed.
- Severity: warning
- Cause: A hook wrote a start tag without its end tag.

Remediation: Close every element that the hook opens; the place is in the message.

## PS3005

- Name: `HookThrew`
- Meaning: A hook threw.
- Severity: error
- Cause: A hook of the program that exports has a mistake.

Remediation: Correct the hook: the exception with its type and message is in the diagnostic.

## PS3006

- Name: `ResourceWasIgnoredByResourcePolicy`
- Meaning: A resource was ignored by the resource policy.
- Severity: info
- Cause: The policy of the options does not allow a file that the page would need.

Remediation: Allow the kind of file in the resource policy, or embed the files in the page.

## PS3007

- Name: `OutputEncodingCannotRepresentSomeCharacters`
- Meaning: The output encoding cannot represent some characters; references written.
- Severity: info
- Cause: The encoding of the options has no form of some characters, so numbers stand for them.

Remediation: Nothing is needed in a browser. Use UTF-8, the default, for a page that people read as text.

## PS3008

- Name: `ClipboardFormatForcedUTF8`
- Meaning: Clipboard format forced UTF-8.
- Severity: info
- Cause: The clipboard format of HTML is always UTF-8, and the options have another encoding.

Remediation: Nothing is needed. Leave out the encoding when the page goes to the clipboard.

## PS3009

- Name: `MediaTooLargeToEmbed`
- Meaning: Media too large to embed; linked.
- Severity: info
- Cause: A media file is greater than a page embeds, so the page has a link to it.

Remediation: Deliver the media file with the page, or raise MaxEmbeddedBytes.

## PS3010

- Name: `ResourceTooLargeForSingleFile`
- Meaning: Resource too large for a single-file export.
- Severity: error
- Cause: A picture or media file is greater than a page in one file may embed.

Remediation: Export to a folder or a ZIP file, whose pages have their files next to them, or raise MaxEmbeddedBytes.

## PS3011

- Name: `AnimationEffectsFellBack`
- Meaning: Animation effects fell back (list attached).
- Severity: info
- Cause: The player of a page has no form of some effects, so it plays the nearest one, mostly a fade.

Remediation: Nothing is needed when a simpler effect is fine. Otherwise choose another effect with setAnimation, such as wipe or fly.

## PS3012

- Name: `TransitionsFellBackToFade`
- Meaning: Transitions fell back to fade.
- Severity: info
- Cause: The player has no form of the transition, so it plays as a fade.

Remediation: Nothing is needed when a fade is fine. Otherwise choose push, wipe, cover, split or zoom with setTransition.

## PS3013

- Name: `TransitionSoundsSkipped`
- Meaning: Transition sounds skipped.
- Severity: info
- Cause: A transition has a sound, and the player of a page plays none.

Remediation: Nothing is needed. Add the sound as audio on the slide when it has to be heard.

## PS3014

- Name: `TemplateRenderError`
- Meaning: Template render error (missing trusted value, strict-mode miss).
- Severity: error
- Cause: A template uses a value that is not there, or one that is not trusted as HTML.

Remediation: Correct the template at the line and column in the message, or give the model the value that it names.

## PS3015

- Name: `TemplateCompileError`
- Meaning: Template compile error (key, line, column).
- Severity: error
- Cause: A template has a mistake in its syntax.

Remediation: Correct the template with the key in the message at the line and column that it names.

## PS3016

- Name: `TemplateLimitExceeded`
- Meaning: Template limit exceeded.
- Severity: error
- Cause: A template repeats or nests more than the limits of the engine allow.

Remediation: Shorten the loop or the nesting in the template, or raise the limit when the template is your own.

## PS3017

- Name: `MergedTableCellsFlattenedInMarkdown`
- Meaning: Merged table cells flattened in Markdown.
- Severity: info
- Cause: Markdown tables have no merged cells, so one cell has the text and the others of the group are empty.

Remediation: Nothing is needed when that reads well. Otherwise split the merged cells, or export to HTML, which has them.

## PS3018

- Name: `LinksOmittedInXAML`
- Meaning: Links omitted in XAML.
- Severity: info
- Cause: XAML files have no links of a presentation.

Remediation: Nothing is needed. Export to HTML or PDF when the links are needed.

## PS3019

- Name: `GIFOutputExceedsMaxExportBytes`
- Meaning: GIF output exceeds MaxExportBytes.
- Severity: error
- Cause: The film is greater than the limits of the export allow.

Remediation: Export fewer slides, a smaller frame size or a lower frame rate, or raise MaxExportBytes.

## PS3020

- Name: `FrameCountExceedsMaxFrames`
- Meaning: Frame count exceeds MaxFrames.
- Severity: error
- Cause: The show has more pictures than the options allow.

Remediation: Export fewer slides or a lower frame rate, or raise MaxFrames when there is enough space.

## PS3021

- Name: `SelectionProducesNoPages4`
- Meaning: The selection produces no pages.
- Severity: error
- Cause: Every selected slide is hidden, or the presentation has no slide.

Remediation: Select slides that are not hidden, or set IncludeHidden on the page selection.

## PS3022

- Name: `MarkdownFlavorCannotExpressConstruct`
- Meaning: Markdown flavor cannot express a construct ({construct}); fallback used.
- Severity: info
- Cause: The flavor of Markdown has no syntax for something in the slides.

Remediation: Choose the flavor github, which has tables, strikethrough and math, or accept the simpler form.
