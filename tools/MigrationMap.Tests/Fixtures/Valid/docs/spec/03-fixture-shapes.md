# 3. Fixture chapter with a coverage matrix

## 4. Functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FIX-001 | A requirement table is not a coverage matrix. | P0 | M0 | U |

## 6. Behaviour

A fenced table is not read:

```markdown
| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `NotAType` | `Nothing` | FR-FIX-999 | P0 | |
```

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Presentation`, `IPresentation` | `Deck` (see [11](11-text-model.md)) | FR-FIX-001, FR-FIX-010..014 | P0 | Notes use `a \| b` and a bare <tag> |
| `Aspose.Slides.DomObject`1` | `Element<T>` | FR-FIX-020 | P1 | |
| `Charts.IChart`, `Charts.ChartType` | `Chart` and `ChartKind` | `FR-FIX-030..035`, SR-FIX-001 | P1 | Partially implemented in M3 |
| — | `PowerSharpOnlyThing` | FR-FIX-040 | P2 | PowerSharp-only rows name no inventoried type |

## 12. AI surface

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `NotACoverageSection` | `Ignored` | FR-FIX-099 | P3 | Tables outside a coverage section are ignored |
