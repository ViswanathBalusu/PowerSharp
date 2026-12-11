# ADR-0001: Original API with feature parity, not an Aspose.Slides clone

Status: Accepted (2026-11-07). The owner may revisit before E01 API review closes.

## Context

The feature target comes from the inventoried public surface of Aspose.Slides 26.11 (1,193 types). That surface uses an interface-per-class pattern, float points for geometry, `System.Drawing` types, and many overloads. Reproducing it would carry legal risk (EULA, copyright in API structure in some jurisdictions) and lock PowerSharp into design choices that do not suit modern .NET (NativeAOT, nullable, spans).

## Decision

PowerSharp defines its own API following [01-architecture](../01-architecture.md#12-public-api-rules). Feature parity is tracked through the coverage matrix in each chapter, not through name compatibility. An optional migration facade (`PowerSharp.Compat.AsposeSlides`) covering the most-used entry points may be built later, only after legal review ([37](../37-compat-out-of-scope.md)).

## Consequences

- Migration needs a guide and the optional facade.
- PowerSharp can use `Length`/`Angle` value types, records for options, extension-method exporters and sealed model classes.
- Coverage matrices must name every inventoried type so nothing is silently dropped.

## Alternatives considered

- Source-compatible clone: rejected for legal risk and design debt.
- No coverage tracking: rejected; scope would drift.
