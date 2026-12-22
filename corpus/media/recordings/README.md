# Recorded decks

No deck recorded in PowerPoint is in the corpus. `RecordingRoundTripTests` builds the markup of [MS-PPTX] itself: `p15:isNarration`, `p14:laserTraceLst` and `p14:showEvtLst` (T15.14.03).

Wanted: a deck recorded with "Record Slide Show" in Microsoft 365 with narration, presenter video, ink and laser pointer. Before it enters the corpus, remove every personal datum, the recorded voice and picture included: record silence and no face.

A screen recording has no published marker, so `MediaFrame.Origin` never reports one.
