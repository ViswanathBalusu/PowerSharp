# 01. Architecture

Status: Draft 0.1 · Area code: ARC · Epic: [E01](../backlog/E01-architecture.md)

## 4. Functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ARC-001 | The model MUST expose a presentation type. | P0 | M1 | U |
| FR-ARC-002 | Agents MUST see a deck view. | P0 | M1 | U |
| FR-ARC-010 | Charts MUST expose series. | P0 | M2 | U |
| FR-ARC-011 | Series MUST keep their order. | P0 | M2 | R |
| FR-ARC-012 | Series SHOULD carry names. | P1 | M2 | U |

## 5. Serialization mapping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ARC-001 | The writer MUST emit one part per slide. | P0 | M1 | R, C |

## 11. Feature coverage matrix

The chart series type is deliberately not covered here.

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Presentation`, `IPresentation` | `Presentation` | FR-ARC-001 | P0 | |
| — | `DeckView` | FR-ARC-002 | P0 | PowerSharp-only |
