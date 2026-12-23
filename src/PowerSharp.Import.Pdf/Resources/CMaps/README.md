# Predefined CMaps

`cmaps.bin` holds the CMaps that a PDF file may name without embedding them (ISO 32000-2 §9.7.5.2) and the CMaps from the CIDs of the character collections of Adobe to Unicode. The PDF import reads it with `PredefinedCMaps` (spec 31 FR-IMP-194 and FR-IMP-198). It is embedded in `PowerSharp.Import.Pdf`.

| Collection | CMaps from codes to CIDs | CMap from CIDs to Unicode |
|---|---|---|
| Adobe-GB1 | The simplified Chinese ones of the standard, such as `GBK-EUC-H` and `UniGB-UTF16-V` | `Adobe-GB1-UCS2` |
| Adobe-CNS1 | The traditional Chinese ones, such as `ETen-B5-H` | `Adobe-CNS1-UCS2` |
| Adobe-Japan1 | The Japanese ones, such as `90ms-RKSJ-H` | `Adobe-Japan1-UCS2` |
| Adobe-Korea1, Adobe-KR | The Korean ones, such as `KSC-EUC-H` | `Adobe-Korea1-UCS2`, `Adobe-KR-UCS2` |

`Identity-H` and `Identity-V` need no data.

The sources are the unchanged files of Adobe in `eng/adobe/cmaps` and `eng/adobe/ucs2`, pinned by commit and SHA-256 in `eng/adobe/versions.json` and licensed under BSD-3-Clause (see `THIRD-PARTY-NOTICES.md`). Do not edit `cmaps.bin`. To write it again:

```bash
dotnet run tools/PdfDataGen/PdfDataGen.cs -- generate
```

The format is described in `tools/PdfDataGen/CMapCompiler.cs`.
