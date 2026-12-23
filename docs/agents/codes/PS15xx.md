# Media and object diagnostic codes PS1501 to PS1512

The diagnostics of media, OLE objects, ActiveX controls, zooms, ink and 3D models (spec 15 section 8). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS1501

- Name: `MediaPartMissingOrRelationshipBroken`
- Meaning: Media part missing or relationship broken.
- Severity: warning
- Raised by: the PPTX reader of media frames
- Example: A video frame whose relationship names a part that the package lacks.

Remediation: The media stays as it is. Set the source again with replaceMedia, or remove the frame.

## PS1502

- Name: `LegacyMediaElementAndP14Media`
- Meaning: Legacy media element and p14:media disagree; p14:media used.
- Severity: warning
- Raised by: the PPTX reader of media frames
- Example: `a:videoFile` and `p14:media` of one frame target different parts.

Remediation: Nothing to do for reading. Write the file again from its producer, or set the source with replaceMedia so that both elements name the same media.

## PS1503

- Name: `InvalidCaptionTrackPreserved`
- Meaning: Invalid caption track preserved.
- Severity: warning
- Raised by: the reader of caption tracks
- Example: A track whose part does not start with `WEBVTT`.

Remediation: The track is kept as it is. Remove it with removeCaptions and add a valid WebVTT file with addCaptions.

## PS1504

- Name: `InvalidOLECompoundFilePreserved`
- Meaning: Invalid OLE compound file preserved.
- Severity: warning
- Raised by: the OLE object readers
- Example: An embedding whose compound file header is damaged.

Remediation: The object is kept as it is. Replace its data with replaceOleData.

## PS1505

- Name: `OLEPreviewMissing`
- Meaning: OLE preview missing; placeholder rendered.
- Severity: warning
- Raised by: the scene builder of OLE frames
- Example: An OLE frame without a preview picture or fallback picture.

Remediation: Give the object a preview with replaceOleData, or show it as an icon with setOleDisplay.

## PS1506

- Name: `ActiveXControlPartMissingOrInvalid`
- Meaning: ActiveX control part missing or invalid.
- Severity: warning
- Raised by: the PPTX reader of ActiveX controls
- Example: A slide that names a control part which is missing.

Remediation: The control is kept as far as the file holds it. Remove it with deleteElement, or create it again with addActiveXControl.

## PS1507

- Name: `LegacyDiagramCouldNotBeConverted`
- Meaning: Legacy diagram could not be converted for rendering.
- Severity: warning
- Raised by: the renderer of legacy diagrams
- Example: A legacy diagram whose VML is missing.

Remediation: The diagram is kept as it is. Convert the file in PowerPoint to SmartArt or shapes.

## PS1508

- Name: `ZoomTargetMissing`
- Meaning: Zoom target missing; stored image rendered.
- Severity: warning
- Raised by: the scene builder of zooms
- Example: A slide zoom whose target slide was deleted.

Remediation: Point the zoom at an existing slide or section with setZoomTarget.

## PS1509

- Name: `InkMLInvalidOrOverLimits`
- Meaning: InkML invalid or over limits; fallback rendered.
- Severity: warning
- Raised by: the InkML reader and the scene builder of ink
- Example: An InkML part with more than 100,000 traces.

Remediation: The ink is kept and its fallback picture is drawn. Check the InkML part and keep it within the limits of traces and points.

## PS1510

- Name: `ThreeDModelInvalidOrPosterStale`
- Meaning: 3D model invalid or poster stale; poster or placeholder rendered.
- Severity: info
- Raised by: the 3D model reader and the scene builder
- Example: A model whose file does not start with `glTF`.

Remediation: Replace the model with a valid binary glTF 2.0 file (addModel3D), or give the frame a current poster picture.

## PS1511

- Name: `MediaProbingIncomplete`
- Meaning: Media probing incomplete (unknown or truncated container).
- Severity: info
- Raised by: media probing
- Example: A truncated MP4 file.

Remediation: Nothing to do if the media plays. Use a complete file in a supported container to get its duration and size.

## PS1512

- Name: `LinkedMediaOrObjectNotResolved`
- Meaning: Linked media or object not resolved.
- Severity: info
- Raised by: the resolution of linked media and objects
- Example: A linked video whose target the resolver does not find.

Remediation: Supply a resource resolver for the link, or embed the media or object instead of linking it.
