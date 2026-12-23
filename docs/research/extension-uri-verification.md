# Verification of the extension table

T21.17.02 (TR-PPTX-008) checks every row of the extension table of [chapter 21 section 5.6](../spec/21-pptx-io.md#56-extension-table), which `PptxExtensionTable` holds in code, against two sources:

1. **The published section.** The pages of [MS-PPTX] and [MS-ODRAWXML] on Microsoft Learn were read on 2026-12-22 and searched for the URI, its parent and its child element. "Element only" means that the page defines the element and not the URI; the URI is then known only from files that PowerPoint wrote ("observed").
2. **A file that PowerPoint wrote.** The named corpus file holds the URI at the parent, in the named part. The files were saved by PowerPoint 16.0 build 20625 (Office Home & Business 2019 retail), not by a Microsoft 365 subscription.

`ExtensionTableCorpusTests` repeats the second check with the corpus: the URI is in the named part at the parent, with the element, and a row marked "not in the corpus" is in none of its PowerPoint files.

| Parent | ext URI | Element | Published in | PowerPoint-written corpus file |
|---|---|---|---|---|
| `p:presentation` | `{521415D9-36F7-43E2-AB2F-B90AF26B5E84}` | `p14:sectionLst` | [MS-PPTX] 2.2.5 | `team-authored/conformance-drawing-strict`, `ppt/presentation.xml` |
| `p:presentation` | `{EFAFB233-063F-42B5-8137-9DF3F51BA10A}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | `team-authored/extension-table-properties`, `ppt/presentation.xml` |
| `p:presentation` | `{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}` | `p15:notesGuideLst` | [MS-PPTX] 2.2.11 | `team-authored/ppt-review-converted`, `ppt/presentation.xml` |
| `p:sldMaster` | `{27BBF7A9-308A-43DC-89C8-2F10F3537804}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | `team-authored/extension-table-properties`, `ppt/slideMasters/slideMaster1.xml` |
| `p:sldLayout` | `{DCECCB84-F9BA-43D5-87BE-67443E8EF086}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | `team-authored/extension-table-properties`, `ppt/slideLayouts/slideLayout1.xml` |
| `p:notesMaster` | `{620B2872-D7B9-4A21-9093-7833F8D536E1}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | `team-authored/extension-table-properties`, `ppt/notesMasters/notesMaster1.xml` |
| `p:handoutMaster` | `{56416CCD-93CA-4268-BC5B-53C4BB910035}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | `team-authored/extension-table-properties`, `ppt/handoutMasters/handoutMaster1.xml` |
| `p:cSld` | `{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}` | `p14:creationId` | [MS-PPTX] 2.2.9 | `team-authored/extension-table-properties`, `ppt/slides/slide1.xml` |
| `p:nvPr` | `{D42A27DB-BD31-4B8C-83A1-F6EECF244321}` | `p14:modId` | [MS-PPTX] 2.2.9 | `team-authored/conformance-text-strict`, `ppt/slides/slide2.xml` |
| `p:sld` | `{6950BFC3-D8DA-4A85-94F7-54DA5524770B}` | `p188:commentRel` | [MS-PPTX] 2.2.10 | not in the corpus |
| `p:cm` | `{C676402C-5697-4E1C-873F-D02D1690AC5C}` | `p15:threadingInfo` | [MS-PPTX] 2.2.10 | `team-authored/extension-table-properties`, `ppt/comments/comment1.xml` |
| `p:cmAuthor` | `{19B8F6BF-5375-455C-9EA6-DF929625EA0E}` | `p15:presenceInfo` | [MS-PPTX] 2.2.10 | not in the corpus |
| `p:presentationPr` | `{E76CE94A-603C-4142-B9EB-6D1370010A27}` | `p14:discardImageEditData` | [MS-PPTX] 2.2.7 | `team-authored/extension-table-properties`, `ppt/presProps.xml` |
| `p:presentationPr` | `{D31A062A-798A-4329-ABDD-BBA856620510}` | `p14:defaultImageDpi` | [MS-PPTX] 2.2.7 | `team-authored/extension-table-properties`, `ppt/presProps.xml` |
| `p:presentationPr` | `{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}` | `p15:chartTrackingRefBased` | [MS-PPTX] 2.2.12 | `team-authored/extension-table-properties`, `ppt/presProps.xml` |
| `p:presentationPr` | `{4599F94E-CEE6-441E-89CC-EB005ECD8F06}` | `a14:m` | [MS-PPTX] 2.2.8 | not in the corpus |
| `p:presentationPr` | `{1BD7E111-0CB8-44D6-8891-C1BB2F81B7CC}` | `readonlyRecommended` | [MS-PPTX] 2.2.16 | not in the corpus |
| `p:showPr` | `{F99C55AA-B7CB-42B0-86F8-08522FDF87E8}` | `p14:browseMode` | [MS-PPTX] 2.2.6 | `team-authored/extension-table-properties`, `ppt/presProps.xml` |
| `p:showPr` | `{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}` | `p14:laserClr` | [MS-PPTX] 2.2.6 | `team-authored/extension-table-properties`, `ppt/presProps.xml` |
| `p:showPr` | `{2FDB2607-1784-4EEB-B798-7EB5836EED8A}` | `p14:showMediaCtrls` | [MS-PPTX] 2.2.4 | `team-authored/extension-table-properties`, `ppt/presProps.xml` |
| `p:sld` | `{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}` | `p14:laserTraceLst` | [MS-PPTX] 2.2.6 | not in the corpus |
| `p:sld` | `{E180D4A7-C9FB-4DFB-919C-405C955672EB}` | `p14:showEvtLst` | [MS-PPTX] 2.2.6 | not in the corpus |
| `p:nvPr` | `{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}` | `p14:media` | [MS-PPTX] 2.2.4 | `team-authored/extension-table-properties`, `ppt/slides/slide1.xml` |
| `p14:media` | `{3AFAAA56-56D3-431D-BCD4-E75A35582382}` | `tracksInfo` | [MS-PPTX] 2.2.4.1 | `team-authored/powersharp-captions-resaved`, `ppt/slides/slide1.xml` |
| `p:nvPr` | `{42D2F446-02D8-4167-A562-619A0277C38B}` | `p15:isNarration` | [MS-PPTX] 2.2.14 | not in the corpus |
| `p:nvPr` | `{386F3935-93C4-4BCD-93E2-E3B085C9AB24}` | `designElem` | [MS-PPTX] 2.2.17 | not in the corpus |
| `p:nvPr` | `{1162E1C5-73C7-4A58-AE30-91384D911F3F}` | `classification` | [MS-PPTX] 2.2.18 | not in the corpus |
| `p:nvPr` | `{E7BDC344-281C-4309-B0C6-D0EE65EED2A8}` | `designPr` | [MS-PPTX] 2.2.19 | not in the corpus |
| `p:sldId` | `{E3EDB536-0D56-4F60-86BA-61A60CA02DAB}` | `designTagLst` | [MS-PPTX] 2.2.20 | not in the corpus |
| `a:blip` | `{28A0092B-C50C-407E-A947-70E740481C1C}` | `a14:useLocalDpi` | [MS-ODRAWXML] 2.3.1.13 | `team-authored/artistic-effect-picture`, `ppt/slides/slide1.xml` |
| `a:blip` | `{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}` | `a14:imgProps` | [MS-ODRAWXML] 2.3.1.9 | `team-authored/artistic-effect-picture`, `ppt/slides/slide1.xml` |
| `a:blip` | `{96DAC541-7B7A-43D3-8B79-37D633B846F1}` | `asvg:svgBlip` | [MS-ODRAWXML] 2.26.1.1 (element only) | `team-authored/svg-picture`, `ppt/slides/slide1.xml` |
| `p:grpSpPr`, `a:grpSpPr` | `{42C33886-CC25-47F2-ACA8-312CCD89CECE}` | `a14:isCanvas` | [MS-ODRAWXML] 2.3.1.10 | not in the corpus |
| `p:spPr`, `a:spPr` | `{53640926-AAD7-44D8-BBD7-CCE9431645EC}` | `a14:shadowObscured` | [MS-ODRAWXML] 2.3.1.12 | `team-authored/ppt-shape-formats-converted`, `ppt/slides/slide21.xml` |
| `p:spPr`, `a:spPr` | `{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}` | `a14:hiddenFill` | [MS-ODRAWXML] 2.3.1.5 (element only) | `team-authored/extension-table-from-ppt`, `ppt/slideMasters/slideMaster1.xml` |
| `p:spPr`, `a:spPr` | `{91240B29-F687-4F45-9708-019B960494DF}` | `a14:hiddenLine` | [MS-ODRAWXML] 2.3.1.6 (element only) | `team-authored/extension-table-from-ppt`, `ppt/slideMasters/slideMaster1.xml` |
| `p:spPr`, `a:spPr` | `{AF507438-7753-43E0-B8FC-AC1667EBCBE1}` | `a14:hiddenEffects` | [MS-ODRAWXML] 2.3.1.4 (element only) | `team-authored/ppt-basic-legacy-converted`, `ppt/theme/theme1.xml` |
| `p:cNvPr`, `a:cNvPr` | `{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}` | `a16:creationId` | [MS-ODRAWXML] 2.25.1.2 (element only) | `team-authored/extension-table-properties`, `ppt/slides/slide1.xml` |
| `p:cNvPr`, `a:cNvPr` | `{C183D7F6-B498-43B3-948B-1728B52AA6E4}` | `adec:decorative` | [MS-ODRAWXML] 2.34.1.1 (element only) | `team-authored/extension-table-properties`, `ppt/slides/slide1.xml` |
| `a:hlinkClick`, `a:hlinkHover`, `a:hlinkMouseOver` | `{A12FA001-AC4F-418D-AE19-62706E023703}` | `ahyp:hlinkClr` | [MS-ODRAWXML] 2.35.1.1 (element only) | not in the corpus |
| `a:gridCol` | `{9D8B030D-6E8A-4147-A177-3AD203B41FA5}` | `a16:colId` | [MS-ODRAWXML] 2.25.1.1 (element only) | `team-authored/conformance-text-strict`, `ppt/slides/slide2.xml` |
| `a:tr` | `{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}` | `a16:rowId` | [MS-ODRAWXML] 2.25.1.5 (element only) | `team-authored/conformance-text-strict`, `ppt/slides/slide2.xml` |
| `a:theme` | `{05A4C25C-085E-4340-85A3-A5531E510DB2}` | `thm15:themeFamily` | [MS-ODRAWXML] 2.4.1.1 (element only) | `team-authored/artistic-effect-picture`, `ppt/theme/theme1.xml` |

## What the check found

- The sections of `a14:hiddenFill`, `a14:hiddenLine` and `a14:hiddenEffects` were in the wrong order; they are 2.3.1.5, 2.3.1.6 and 2.3.1.4.
- [MS-ODRAWXML] 2.10 is the SmartArt drawing namespace. `a16:colId` and `a16:rowId` are defined in 2.25.1.1 and 2.25.1.5, which do not publish their URIs, so both rows are observed.
- `thm15:themeFamily` is published, as an element, in [MS-ODRAWXML] 2.4.1.1; the URI is observed.
- Shape properties stand in a slide as `p:spPr`, so the four rows of `a:spPr` have both parents.
- [MS-ODRAWXML] 2.3.1.10 calls `a14:isCanvas` an extension of `grpSp`, not of `grpSpPr`. No file settles it; the table keeps its parents until one does.

## Rows without a file

17 rows have no PowerPoint-written file in the corpus, so the rule of TR-PPTX-008 is met for them by the published section alone. For the rows marked "element only" nothing here confirms the URI. The two `extension-table` files hold what a few calls of the object model gave; a comment added with a provider and a user id was saved without `p15:presenceInfo`, and setting `ReadOnlyRecommended` failed. Designer, classification, narration, captions, recordings and modern comments were not tried. A file that has one joins the corpus and its row here; the test names the row as soon as that happens.
