# API review: SmartArt model (T18.02.07)

Scope: the public types of `PowerSharp.SmartArt` (spec 18 section 3), checked on 2026-12-23 against API1 to API12 ([spec 01](../../spec/01-architecture.md) section 12) and IR-SMA-001 to 005 ([spec 18](../../spec/18-smartart.md)). The baseline is `src/PowerSharp/PublicAPI.Unshipped.txt`. This is the review of the author; the owner of the API still has to approve it.

| Checklist item | Result |
|---|---|
| Public classes and records are sealed | Met. Every public class and record of the namespace is `sealed` or static. |
| Lists are `IReadOnlyList` with mutation methods | Met. `Nodes`, `Children`, `GetAllNodes()`, `Points`, `Connections` and `Shapes` are read-only; the tree is changed through `AddNode`, `InsertNode`, `AddChild`, `InsertChild`, `Remove`, `MoveTo`, `Promote`, `Demote` and `SetNodes`. |
| Advanced members carry `EditorBrowsable(Advanced)` | Met for the ways below the node model: `SmartArtDiagram.Data`, `ISmartArtLayoutService`, the layout request and result records, and the transitions of a node. |
| `Length`, `Angle` and `Ratio` | Not met in two places, see below. |
| Analyzers | `PublicApiAnalyzers` and the PowerSharp API analyzers pass with the build. |

## Points to decide

1. `PointCustomPlacement` holds the integers of `dgm:prSet` (`custAng`, `custScaleX` and the others). The type shows the data model of the file, not an editing surface. Default: keep the integers; the typed values are those of `CustomPlacement`, which the node model uses.
2. `SmartArtFitReport.FontSizePt` and `OverflowPt` are `float` points, as the text fit reports of the renderer are. Default: keep them; change them to `Length` before 1.0 if the text fit reports change too.
