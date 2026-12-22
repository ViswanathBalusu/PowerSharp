# Media and object operation error codes PSA1501 to PSA1517

The error catalog of the media and object operations (spec 15 section 12.4). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)). Operations that are not yet implemented raise nothing.

## PSA1501

- Name: `UnsupportedOrUnrecognizedMediaData`
- Meaning: Unsupported or unrecognized media data.
- Severity: error
- Raised by: `addMedia`, `replaceMedia`, `setPosterFrame`

Remediation: Lists recognized containers; suggests giving a content type

## PSA1502

- Name: `MediaOrFileSourceNotFound`
- Meaning: Media or file source not found or not allowed.
- Severity: error
- Raised by: every media source

Remediation: Names the source

## PSA1503

- Name: `TimeOutOfRange`
- Meaning: Time out of range (trim, fade or bookmark).
- Severity: error
- Raised by: `addMedia`, `setMediaTrim`, `setMediaBookmarks`

Remediation: Gives the media duration when known

## PSA1504

- Name: `InvalidCaptionData`
- Meaning: Invalid caption data.
- Severity: error
- Raised by: `addCaptions`

Remediation: Gives the line number and expected syntax

## PSA1505

- Name: `InvalidOLESource`
- Meaning: Invalid OLE source.
- Severity: error
- Raised by: the OLE operations

Remediation: Names the problem (empty data, unsupported document type)

## PSA1506

- Name: `LinkedTargetNotAllowed`
- Meaning: Linked target not allowed (absolute local or UNC path).
- Severity: error
- Raised by: `addMedia`, `replaceMedia` and the OLE operations

Remediation: Suggests embedding, or the option that allows local links

## PSA1507

- Name: `ZoomTargetNotFound`
- Meaning: Zoom target not found.
- Severity: error
- Raised by: the zoom operations

Remediation: Lists nearby slides or sections

## PSA1508

- Name: `SummaryZoomNeedsAtLeastOne`
- Meaning: Summary zoom needs at least one section.
- Severity: error
- Raised by: the zoom operations

## PSA1509

- Name: `InvalidInkData`
- Meaning: Invalid ink data.
- Severity: error
- Raised by: the ink operations

Remediation: Points at the trace and point

## PSA1510

- Name: `ActiveXCreationRequiresAllowActiveX`
- Meaning: ActiveX creation requires allowActiveX: true.
- Severity: error
- Raised by: `addActiveXControl`

## PSA1511

- Name: `ActiveXControlNotEditableOrProperty`
- Meaning: ActiveX control not editable or property unknown.
- Severity: error
- Raised by: the ActiveX operations

Remediation: Names the persistence kind

## PSA1512

- Name: `NoCaptionGeneratorConfigured`
- Meaning: No caption generator configured.
- Severity: error
- Raised by: `generateCaptions`

Remediation: Names the PowerSharp.Ai registration

## PSA1513

- Name: `InvalidGlTFBinaryModel`
- Meaning: Invalid glTF binary model.
- Severity: error
- Raised by: `addModel3D`

Remediation: Names the failed check

## PSA1514

- Name: `TargetKindDoesNotSupportOperation`
- Meaning: Target kind does not support the operation.
- Severity: error
- Raised by: every media and object operation

Remediation: Names the kind

## PSA1515

- Name: `LegacyDiagramKindCannotBeConverted`
- Meaning: Legacy diagram kind cannot be converted to SmartArt.
- Severity: error
- Raised by: `convertLegacyDiagram`

Remediation: Suggests to: "group"

## PSA1516

- Name: `PreviewImageCannotBeGenerated`
- Meaning: A preview image cannot be generated; supply one (warning).
- Severity: warning
- Raised by: the OLE and zoom operations (warning)

## PSA1517

- Name: `CaptionsNotGeneratedInDryRun`
- Meaning: This is a dry run, so the caption generator was not called; a real run generates the captions (warning).
- Severity: warning
- Raised by: `generateCaptions` in a dry run

Remediation: Apply without dryRun to generate the captions
