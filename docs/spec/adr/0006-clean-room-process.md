# ADR-0006: Clean-room process

Status: Accepted (2026-11-07)

## Context

The feature inventory came from inspecting Aspose.Slides metadata ([research](../../research/aspose-slides-inspection/README.md)). PowerSharp must not contain Aspose code, algorithms copied from decompiled code, or text from Aspose documentation.

## Decision

1. The research folder is the only place Aspose-derived facts live. It holds names, signatures, counts and dependency facts, not code.
2. Implementers (people and agents) work from the spec and public standards. They do not open, decompile or execute Aspose binaries, and they do not read Aspose documentation while implementing.
3. Behaviour questions are answered from public standards, Microsoft open specifications ([MS-PPT], [MS-OI29500], [MS-ODRAW] and others), or by observing files the team creates in PowerPoint or LibreOffice.
4. Built-in libraries that no standard publishes (SmartArt layout definitions, animation preset templates, default themes, icons, sample templates) are authored by the team, with authorship recorded in the commit history.
5. Every pull request template includes a clean-room attestation checkbox.
6. Counsel reviews the Aspose EULA and this process before the first public release, and again before any compatibility facade ships.

## Consequences

Some behaviours take longer to match because they are derived from standards and observation. The project keeps a defensible provenance record.
