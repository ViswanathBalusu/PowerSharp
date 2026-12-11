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

```markdown
| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ARC-999 | Rows inside a code fence are ignored. | P9 | M9 | Z |
```

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Presentation`, `IPresentation` | `Presentation` | FR-ARC-001 | P0 | |
| Charts.IChartSeries | `ChartSeries` | FR-ARC-010..012 | P0 | |
| — | `DeckView` | FR-ARC-002 | P0 | PowerSharp-only |

## 13. Open questions

1. Namespace of the model. Proposed default: `PowerSharp.Model`. Decides: E01 API review.
2. Default comment storage. Proposed default: modern. Owner decides. Tracked as D-001.
3. Default theme typefaces. Proposed default: Arial. Owner decides.
4. Whether series group by name. Proposed default: no. Tracked as D-999.
5. ~~Old question~~ Decided: no.
6. Fallback font list that is long enough
   to continue on a second line. Resolved by E12 with reference renders.
7. Retention of thumbnails in saved files. Proposed default: keep. Lead decides.
8. Hatch fills for ODP. Proposed default: preserve. Counsel confirms. Decides: E14.
9. Anything else the team has not thought about yet.
10. Tracked as D-002 and D-001.

```text
11. Numbered text inside a code fence is not a question.
```

## 14. Notes

1. A numbered list outside the section is not an open question.
