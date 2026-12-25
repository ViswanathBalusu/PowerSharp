# HTML and animation request error codes PSA3001 to PSA3006

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 30 section 12.4).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSA3001

- Name: `TemplateOverrideDoesNotCompile`
- Meaning: A template override does not compile.
- Cause: A template of the request has a mistake in its syntax.

Remediation: Correct the template at the line and column that the message names, or leave it out for the built-in one.

## PSA3002

- Name: `ShapeAttributesEntryIsInvalid2`
- Meaning: A shapeAttributes entry is invalid.
- Cause: An id, a class or a data name of shapeAttributes is not valid.

Remediation: Correct the member that jsonPointer names; the message has the rule for its value.

## PSA3003

- Name: `FrameOrGIFLimitsWould`
- Meaning: Frame or GIF limits would be exceeded (count or size estimate).
- Cause: The film or the pictures of the request would be greater than the limits.

Remediation: Ask for fewer times or steps, a lower frame rate or a smaller frame size.

## PSA3004

- Name: `RequestSuppliesHooksTrustedHTMLScripts`
- Meaning: The request supplies hooks, trusted HTML, scripts or a custom engine.
- Cause: The request has hooks, trusted HTML, scripts or an engine, which are code.

Remediation: Leave the member out. Only code that uses the library can set it.

## PSA3005

- Name: `ConvertTextToHtmlTargetHasNoTextBody`
- Meaning: convertTextToHtml target has no text body.
- Cause: The target of convertTextToHtml is a shape without text, such as a picture.

Remediation: Use a ref in expected, which are the nearest elements with text, or read the deck again.

## PSA3006

- Name: `RenderAnimationFramesTimesOrStepsAreOut`
- Meaning: renderAnimationFrames times or steps are out of range.
- Cause: A time is after the end of the slide, or a step is greater than the number of clicks.

Remediation: Use times and steps inside the ranges in expected, which are those of the slide.
