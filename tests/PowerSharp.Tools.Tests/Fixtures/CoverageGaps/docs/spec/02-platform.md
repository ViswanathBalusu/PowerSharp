# 02. Platform

Status: Draft 0.1 · Area code: PLT

## 4. Functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PLT-001 | The build MUST be reproducible. | P0 | M0 | U |
| FR-PLT-002 | Packages MUST carry a license. | P0 | M0 | A |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Export.MarkdownSaveOptions+MarkdownImageSavingHandler, `Export.NotInInventory` | `MarkdownExportOptions.ImageHandler` | FR-PLT-001 | P1 | Second name is unknown |
| none | `BuildInfo` | FR-PLT-002 | P2 | PowerSharp-only |
