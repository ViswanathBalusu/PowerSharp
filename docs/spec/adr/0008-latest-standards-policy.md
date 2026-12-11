# ADR-0008: Latest-standards policy

Status: Accepted (2026-11-07, owner direction: "we always should be following the latest standards")

## Context

Presentation software sits on dozens of standards that keep moving: OOXML extensions ship with every Microsoft 365 release, PDF 2.0 and its PDF/A-4 and PDF/UA-2 profiles have replaced older baselines for new work, Unicode adds characters and changes algorithms every September, image formats such as PNG gained APNG and HDR metadata in its third edition, and agent protocols such as MCP revise often. Libraries that pin old editions accumulate silent incompatibilities.

## Decision

1. **Newest edition is normative.** Each chapter cites the newest published edition (or the newest revision of a Microsoft open specification) as normative. Older editions are supported for reading and, where users need them, for writing (for example PDF/A-1b, PDF 1.7, ECMA-376 1st edition "2006" conformance).
2. **Record the revision.** `docs/standards/README.md` (E00) records the exact edition or revision and the date used. A spec change that moves to a newer edition updates that entry in the same pull request.
3. **Review cadence.** A scheduled check each quarter (E00) compares the recorded revisions against the publishers' current ones and opens issues for new editions. Unicode data is regenerated from the UCD for each new Unicode version within one PowerSharp release.
4. **Drafts are not normative.** Working drafts (for example WCAG 3.0, SVG 2 features not implemented by browsers) may guide P2/P3 work but never replace a published standard.
5. **Defaults favour current standards with compatibility in mind.** When a newer standard changes defaults (for example PDF 2.0 output), the chapter states the default and the compatibility trade-off explicitly.

## Baseline as of 2026-11-07

The "AI and agents" row was updated on 2026-12-05: MCP moved from 2025-11-25 to 2026-07-28, and the A2A, AG-UI and A2UI protocols were added with [ADR-0010](0010-agent-host-and-web-app.md).

| Area | Normative baseline | Also supported |
|---|---|---|
| Office Open XML | ECMA-376 Parts 1 and 4 5th edition (2016), Part 2 5th edition (2021), Part 3 (MCE); ISO/IEC 29500:2016 with amendments; latest [MS-PPTX], [MS-ODRAWXML], [MS-OI29500], [MS-OE376], [MS-OSHARED] | ECMA-376 1st edition (2006) conformance |
| Binary Office | Latest [MS-PPT], [MS-ODRAW], [MS-CFB], [MS-OFFCRYPTO], [MS-OVBA], [MS-OFFMACRO], [MS-OLEPS], [MS-OLEDS], [MS-OFORMS], [MS-LCID] (language identifiers) | PowerPoint 95 (read, P3) |
| Metafiles | Latest [MS-EMF], [MS-EMFPLUS], [MS-WMF] | |
| OpenDocument | ODF 1.3 (OASIS 2021) | ODF 1.2; ODF 1.4 once an OASIS Standard |
| PDF | ISO 32000-2:2020 (PDF 2.0); PDF/A-4 (ISO 19005-4:2020); PDF/UA-2 (ISO 14289-2:2024) with WTPDF 1.0; PAdES baseline (ETSI EN 319 142-1) | PDF 1.4–1.7; PDF/A-1/2/3; PDF/UA-1 |
| XPS | ECMA-388 (OpenXPS) | Microsoft XPS 1.0 |
| Signatures | XML-DSig 1.1; XAdES baseline (ETSI EN 319 132-1); RFC 3161 timestamps; SHA-256 or stronger for new signatures | SHA-1 verification only |
| Text | Unicode 17.0 or later (UAX #9, #14, #24, #29, #50, UTS #51 at the matching revision); OpenType 1.9.1 or later incl. variable and COLRv1 color fonts; WOFF 2.0 | WOFF 1.0, EOT/MTX for embedded PPTX fonts |
| Images | PNG 3rd edition (W3C 2025: APNG, cICP, eXIf); JPEG (ITU-T T.81, T.871 JFIF); EXIF 3.0; WebP (RFC 9649); TIFF 6.0 + BigTIFF; GIF89a; ICC.1:2022 | AVIF 1.1, JPEG XL (ISO/IEC 18181-1:2024), HEIC as P3 decode |
| Vector | SVG 1.1 Second Edition, plus widely implemented SVG 2 features for input | |
| 3D | glTF 2.0 (ISO/IEC 12113:2022) for embedded 3D models | |
| Media, captions and ink | ISO/IEC 14496-12 (ISO base media file format) for media probing; WebVTT (W3C) for captions; InkML (W3C) for ink | |
| Language tags | BCP 47 (RFC 5646 with RFC 4647 matching) | |
| Web output | WHATWG HTML Living Standard; WAI-ARIA 1.2; CSS current Recommendations; MathML Core | |
| Markdown | CommonMark 0.31.2; GitHub Flavored Markdown | The 24 dialects in the inventory |
| Accessibility | WCAG 2.2 (W3C 2023); EN 301 549; European Accessibility Act (applies since 28 June 2025) | |
| AI and agents | Model Context Protocol 2026-07-28 or later, with its Tasks extension and MCP Apps 2026-01-26; Agent2Agent (A2A) protocol 1.0; AG-UI protocol 1.0; A2UI 1.0; JSON Schema 2020-12; RFC 6902 JSON Patch; OpenTelemetry generative-AI semantic conventions; C2PA 2.2 or later; IPTC Digital Source Type vocabulary; EU AI Act Article 50 transparency (applies from 2 August 2026) | MCP 2025-11-25 and earlier through the legacy handshake ([39](../39-ai-services-mcp.md) FR-AIS-126) |
| Localization | XLIFF 2.1 (OASIS) | XLIFF 2.2 when approved |
| Reports | SARIF 2.1.0 (OASIS) for lint and analysis output | |
| Supply chain | SPDX 3.0 or CycloneDX 1.6+ SBOMs; SLSA build provenance; OpenSSF Scorecard | |
| Platform | .NET 10 (LTS), C# 14; Rust edition 2024 on the latest stable toolchain | |

## Consequences

- More up-front work (PDF 2.0, PDF/UA-2, PNG 3rd edition, Unicode 17) but fewer migrations later.
- Chapters must state which edition each requirement follows and how older editions are handled.
- E00 owns the standards index and the quarterly review task.
