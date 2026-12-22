# Flat OPC acceptance

Checks that PowerPoint opens flat XML output without a repair (FR-PPTX-202; T21.08.03). The ZIP to flat XML to ZIP round trip is automated in
`tests/PowerSharp.Conformance/Pptx/FlatOpcRoundTripTests.cs`; the opening in PowerPoint is part of the
[PowerPoint acceptance run](powerpoint-acceptance.md), whose `*.flat.xml` files are the flat output of every deck.

## Record

| Date | PowerPoint | Flat XML files | Result |
|---|---|---|---|
| 2026-12-22 | 16.0 build 20625, 32-bit, Office Home & Business 2019 retail | 63 | 61 opened with their number of slides. The other 2 are hand-patched decks that PowerPoint refuses in every form, their input included. |

A flat document holds the presentation content type whatever the variant of the source: PowerPoint 16.0 saves a template, a show and a macro-enabled
presentation as XML with `application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml`.
