# Lint rules PSL2201 to PSL2203

The lint rules about binary PowerPoint files (spec 22). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL2201

- Name: `ElementWouldBeLostOrApproximated`
- Meaning: An element would be lost or approximated with severity Major or DataLoss when saved as PPT (one finding per loss feature and element).
- Severity: warning
- Raised by: lint

Remediation: Keep the PPTX, or accept the loss. The message has the feature and what is written in its place.

## PSL2202

- Name: `ParagraphLevelsDeeperThan5`
- Meaning: Paragraph levels deeper than 5 (threshold configurable).
- Severity: info
- Raised by: lint

Remediation: Reduce the level of the paragraphs with `setParagraphFormat`; the format has five.

## PSL2203

- Name: `EmbeddedVideoOrNonWAVAudio`
- Meaning: Embedded video or non-WAV audio would become a poster frame.
- Severity: warning
- Raised by: lint

Remediation: Keep the PPTX, or let the host write the media files beside the presentation.
