# Standards reference index

Task T00.04.01 · Requirement FR-GEN-005 · Policy: [ADR-0008](../spec/adr/0008-latest-standards-policy.md) · Recorded: 2026-12-11

This is the one place that lists every standard, specification and protocol the PowerSharp spec (chapters 00-41 and the ADRs) cites. Each entry gives the edition or revision that is normative, the publisher, the official URL, the license situation and the SHA-256 of the copy used.

## How to read and maintain this index

- **Newest edition is normative** (ADR-0008 decision 1). The "Edition / revision" column records the edition the spec cites. Where the spec says "latest", the cell says so and the exact revision is recorded when a copy is first fetched or verified. A spec change that moves to a newer edition updates the entry in the same pull request (ADR-0008 decision 2).
- **Key column.** Every backticked token in the first column is an accepted citation spelling. The citation check of T00.04.02 reads these tokens. A citation in the spec of the form `ECMA-NNN...`, `ISO ...`, `ISO/IEC ...` or `[MS-XXX]` matches an entry when the citation starts with one of that entry's keys (so `ECMA-376-1:2016 §20.1.2.3.14` matches the key `ECMA-376-1:2016`, and `ISO 32000-2 §8.7.4.5` matches `ISO 32000-2`). Keys are the exact spellings used in the spec. Do not "fix" a spelling here without fixing the chapter too.
- **Fetch column** (`yes` or `no`) tells the fetch script of T00.04.02 whether it may download the document into `docs/standards/cache/`. `no` means the document is paid, its terms forbid automated copying, it is a living web page without a stable snapshot, or it has no stable URL. Fetched files are never committed.
- **SHA-256 column.** Nothing has been downloaded yet, so every cell is "—". The fetch script of T00.04.02 records the SHA-256 of each copy it fetches into this table. For `Fetch = no` entries the hash is recorded by hand if the owner obtains a licensed copy; otherwise the cell stays "—" and the edition column is the record.
- **Review cadence.** The quarterly check (E00, ADR-0008 decision 3) compares each edition cell with the publisher's current one.
- **No document in this index may be copied into the repository.** The spec cites clauses by number or name; it never reproduces standard text.

### License legend

| Code | Meaning |
|---|---|
| ECMA | Ecma International standards are free to download; Ecma's copyright notice allows copying and distributing the unmodified document with the notice. Redistributable. |
| MSOS | Microsoft Open Specifications: free download. The IP notice allows copies to develop implementations and distribution of included schemas and code samples. The Open Specification Promise covers implementation. Not for republication in this repository; local cache only. |
| W3C | W3C Document License (or W3C Software and Document Notice): unmodified copies with attribution are allowed. Redistributable. |
| WHATWG | WHATWG standards: text under CC BY 4.0. Redistributable with attribution. Living documents; a snapshot is dated at fetch time. |
| IETF | IETF Trust legal provisions: RFCs may be copied unmodified. Redistributable. |
| OASIS | OASIS Standards: the document may be copied and furnished to others if the notice is kept. Redistributable. |
| UNI | Unicode Terms of Use / Unicode License v3: free to copy. Redistributable. |
| NIST | US government publication, public domain. Redistributable. |
| OPEN | Published under an open license (CC BY, CC0, Apache-2.0, MIT or similar) named in the note. Redistributable. |
| FREE | Free to read or download, but redistribution is not granted or is restricted. Not fetched. |
| ISO | ISO, IEC, ITU or other standards-body copyright, normally paid. Not fetched. Even where a free reading copy exists (ISO publicly available standards, ITU-T recommendations, PDF Association sponsored copy), the file is not redistributable. |
| PAID | Paid, third-party copyright. Not fetched. |
| LAW | Legislation published by an official journal (EUR-Lex). Reuse is permitted. |
| LIT | Academic or book reference: not a standard, no URL needed. |

## 1. Office Open XML and Microsoft Office formats

Chapters 04, 06-23, 31-33, 36. ECMA-376 5th edition is normative; the 1st edition (2006) is read, and written for the `Ecma376First` class ([MS-OE376]).

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `ECMA-376` | Office Open XML File Formats (all parts), including the electronic attachments `presetShapeDefinitions.xml` and `presetTextWarpDefinitions.xml`, the Annex A schemas and the transitional/strict schemas | 5th edition (Part 1 2016, Part 2 2021, Part 3 and Part 4 see rows below); 1st edition (2006) for reading | Ecma International | https://ecma-international.org/publications-and-standards/standards/ecma-376/ | yes | ECMA | 58970cd76557a2d8c74b22098ee6dd36d39f8f01ab7efcaf3677cab98b13b6af |
| `ECMA-376-1:2016`, `ECMA-376-1:2006`, `ECMA-376-1` | ECMA-376 Part 1: Fundamentals and Markup Language Reference (PresentationML, DrawingML, SpreadsheetML, WordprocessingML, Office Math) | 5th edition, December 2016 (= ISO/IEC 29500-1:2016 with amendments); 1st edition 2006 (read). Chapters 16 and 17 rely on §21.2 (DrawingML charts) | Ecma International | https://ecma-international.org/publications-and-standards/standards/ecma-376/ | yes | ECMA | 58970cd76557a2d8c74b22098ee6dd36d39f8f01ab7efcaf3677cab98b13b6af |
| `ECMA-376-2:2021`, `ECMA-376-2:2016`, `ECMA-376-2:2006`, `ECMA-376-2` | ECMA-376 Part 2: Open Packaging Conventions | 5th edition, December 2021 (= ISO/IEC 29500-2:2021); 1st edition 2006 (read). `ECMA-376-2:2016` is a spelling in chapters 14 and 18, see open issues | Ecma International | https://ecma-international.org/publications-and-standards/standards/ecma-376/ | yes | ECMA | 58970cd76557a2d8c74b22098ee6dd36d39f8f01ab7efcaf3677cab98b13b6af |
| `ECMA-376-3:2015`, `ECMA-376-3:2016`, `ECMA-376-3` | ECMA-376 Part 3: Markup Compatibility and Extensibility | 5th edition (chapters 06, 21 and 36 cite 2015; chapter 20 cites 2016, see open issues) (= ISO/IEC 29500-3:2015) | Ecma International | https://ecma-international.org/publications-and-standards/standards/ecma-376/ | yes | ECMA | 58970cd76557a2d8c74b22098ee6dd36d39f8f01ab7efcaf3677cab98b13b6af |
| `ECMA-376-4:2016`, `ECMA-376-4` | ECMA-376 Part 4: Transitional Migration Features (VML and other Transitional-only content) | 5th edition, December 2016 (= ISO/IEC 29500-4:2016) | Ecma International | https://ecma-international.org/publications-and-standards/standards/ecma-376/ | yes | ECMA | 58970cd76557a2d8c74b22098ee6dd36d39f8f01ab7efcaf3677cab98b13b6af |
| `ISO/IEC 29500-1:2016`, `ISO/IEC 29500-2:2021`, `ISO/IEC 29500-3:2015`, `ISO/IEC 29500-4:2016`, `ISO/IEC 29500-4`, `ISO/IEC 29500` | Information technology - Document description and processing languages - Office Open XML File Formats, Parts 1-4 | Part 1 2016, Part 2 2021, Part 3 2015, Part 4 2016, with amendments | ISO/IEC JTC 1/SC 34 | https://www.iso.org/standard/71691.html (Part 1; Parts 2-4 via the ISO catalogue) | no | ISO | — |
| `[MS-OI29500]` | Office Implementation Information for ISO/IEC 29500 Standards Support | Revision 25.0 (2026-08-18), as pinned in chapters 07, 08, 21 and used by the chart tables of chapters 16 and 17 | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/ | yes | MSOS | 3f0eac4c468799fa1e3903828e44380b265a973fa082810fe83c477f37b4df20 |
| `[MS-PPTX]` | PowerPoint (.pptx) Extensions to the Office Open XML File Format | Revision 25.0 (2024-08-20), as pinned in chapters 07, 08, 21 | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_standards/ms-pptx/ | yes | MSOS | 7c1f6f80974fc1be2eefb98cf8d9f814bf179f2f1cf6e9d1b08aa6526ca7dc9b |
| `[MS-ODRAWXML]` | Office Drawing Extensions to Office Open XML Structure | Revision 35.0 (2026-10-06), as pinned in chapters 07, 08, 21 and used by the chart tables of chapters 16 and 17 | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_standards/ms-odrawxml/ | yes | MSOS | a064965439580f25a08067cdc31560c2ee173139d227e2b0f48e48ea551f5dc3 |
| `[MS-OE376]` | Office Implementation Information for ECMA-376 Standards Support | Revision 4.1 (2022-08-16), as pinned in chapter 21 | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oe376/ | yes | MSOS | 46ce1c8ffaa6ae501061bcf7496c2b70f77d7f692f543de42ca9f45ffba28633 |
| `[MS-XLSX]` | Excel (.xlsx) Extensions to the Office Open XML SpreadsheetML File Format | Revision 31.0 (2026-11-18); the future-function list of spec 16 section 6.11.8 was verified against it by T16.20.05 | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_standards/ms-xlsx/ | yes | MSOS | 190f3af45b20bc436a34013073abdb6b80e57024e0b30b5c6de6d0938017395e |
| `[MS-OFFMACRO]` | Office Macro-Enabled File Format (ActiveX control parts, macro-enabled content types) | Latest revision (the Learn page showed 1.5, 2016-09-14, when checked; confirm at fetch) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_standards/ms-offmacro/ | yes | MSOS | 5a6a504419ac540feb2e23d6822c4bfa70f6135229448dcfcde7ce143cc71bac |
| `[MS-PPT]` | PowerPoint (.ppt) Binary File Format | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-ppt/ | yes | MSOS | 7f82ddf5e5e10bce5b4ec0e4245e1a8d726d09cc3bb66b13dee503f14b9ebaa0 |
| `[MS-ODRAW]` | Office Drawing Binary File Format | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-odraw/ | yes | MSOS | cd028db37d596168d10afa92bf83ca0d262e0238489f5f268cb531c6fc667e25 |
| `[MS-CFB]` | Compound File Binary File Format | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-cfb/ | yes | MSOS | — |
| `[MS-OFFCRYPTO]` | Office Document Cryptography Structure | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-offcrypto/ | yes | MSOS | f1b8fc6057b345017734f1c7fa097904b7915985ab505b4f78b80b54ec2cbb62 |
| `[MS-OVBA]` | Office VBA File Format Structure | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-ovba/ | yes | MSOS | 861a50f091a921e219e7a470f33121dbfe9cbdb9ef0c289715495ccef6754cf7 |
| `[MS-OSHARED]` | Office Common Data Types and Objects Structures | Revision 11.1 (2025-11-13), as pinned in chapter 21 | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-oshared/ | yes | MSOS | 2d21a567bf736a85765249945f8b644b3d41c45a29fdf12edc154bbced9abb75 |
| `[MS-OLEDS]` | Object Linking and Embedding (OLE) Data Structures | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-oleds/ | yes | MSOS | — |
| `[MS-OLEPS]` | Object Linking and Embedding (OLE) Property Set Data Structures | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-oleps/ | yes | MSOS | — |
| `[MS-OFORMS]` | Office Forms Binary File Format Structure (Microsoft Forms 2.0 controls) | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-oforms/ | yes | MSOS | cfea5c027aefd0c088ee058022ee709505dc1cf516fd8a822c7bf79c3975eeea |
| `[MS-EMF]` | Enhanced Metafile Format | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-emf/ | yes | MSOS | e7785bfc920ccf8d605f34a64777831f7974941bd7ba6a32fc785c268311f2c4 |
| `[MS-EMFPLUS]` | Enhanced Metafile Format Plus Extensions | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-emfplus/ | yes | MSOS | 40313d2049d965fe2a9fec854433c49d1d0d1f9276bf0f745e27d6111dda969b |
| `[MS-WMF]` | Windows Metafile Format | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-wmf/ | yes | MSOS | 1a67fda25a4e46090dd67b4ed04bbd0728271718c8bfb3bbb2ca292817f83785 |
| `[MS-LCID]` | Windows Language Code Identifier (LCID) Reference | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-lcid/ | yes | MSOS | e3ea783342a176d0f7e3de10b5a6da1f1a3ab2c3838db81a9616469c61aaf994 |
| `[MS-XAML]` | XAML Object Mapping Specification 2006 | Latest revision (not pinned) | Microsoft | https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-xaml/ | yes | MSOS | — |
| `Microsoft Office flat OPC format` | Flat OPC (`http://schemas.microsoft.com/office/2006/xmlPackage`) | No standard; behaviour derived from files PowerPoint saves as "PowerPoint XML Presentation" (chapter 06) | Microsoft | — | no | FREE | — |
| `HTML Clipboard Format (CF_HTML)` | HTML Clipboard Format as documented by Microsoft | Documentation page, not versioned | Microsoft | https://learn.microsoft.com/en-us/windows/win32/dataxchg/html-clipboard-format | no | FREE | — |
| `Microsoft ICO/CUR container` | ICO and CUR file structures (ICONDIR, ICONDIRENTRY) | Documentation, not versioned | Microsoft | https://learn.microsoft.com/en-us/previous-versions/ms997538(v=msdn.10) | no | FREE | — |
| `Windows code pages` | Windows code pages (via `System.Text.Encoding.CodePages`) | Documentation, not versioned | Microsoft | https://learn.microsoft.com/en-us/windows/win32/intl/code-page-identifiers | no | FREE | — |

## 2. OpenDocument, XPS and PDF families

Chapters 06, 23, 27, 28, 31, 36. ODF 1.3 is normative; PDF 2.0, PDF/A-4 and PDF/UA-2 are normative for new output.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `ODF 1.3`, `OASIS Open Document Format for Office Applications (OpenDocument) Version 1.3`, `OASIS ODF 1.3` | Open Document Format for Office Applications (OpenDocument) Version 1.3, Parts 1-4 and RelaxNG schemas | OASIS Standard, 2021-06 | OASIS | https://docs.oasis-open.org/office/OpenDocument/v1.3/os/ | yes | OASIS | a979fe1bd66c98e5faeb3f6b531618ded3bc9d49e9c613ad82814e457e34e704 |
| `ODF 1.2`, `ISO/IEC 26300:2015` | Open Document Format for Office Applications (OpenDocument) Version 1.2 | OASIS Standard 2011; ISO/IEC 26300:2015 (read) | OASIS; ISO/IEC | https://docs.oasis-open.org/office/v1.2/OpenDocument-v1.2.html | yes (OASIS text) | OASIS (ISO edition: ISO) | 183d5ad3f1c0717aef833f5e1951481bb6853f526c641593e955ebf835270f97 |
| `ODF 1.1`, `ODF 1.0` | OpenDocument Version 1.1 and 1.0 | OASIS Standards 2007 and 2005 (read only) | OASIS | https://docs.oasis-open.org/office/v1.1/OS/OpenDocument-v1.1.html | yes | OASIS | — |
| `ODF 1.4` | OpenDocument Version 1.4 | Tracked; not yet an OASIS Standard (ADR-0008, chapter 23). Not normative until approved | OASIS | https://www.oasis-open.org/committees/tc_home.php?wg_abbrev=office | no | OASIS | — |
| `ECMA-388` | Open XML Paper Specification (OpenXPS) | 1st edition, June 2009 | Ecma International | https://ecma-international.org/publications-and-standards/standards/ecma-388/ | yes | ECMA | c70189a6952f1bc80b7d7228cfaf222afc183643337378756e057e2ea900b55a |
| `Microsoft XML Paper Specification (XPS) 1.0`, `XPS 1.0`, `MS-XPS 1.0` | XML Paper Specification 1.0 (`http://schemas.microsoft.com/xps/2005/06`) | 1.0, October 2006 (compatibility) | Microsoft | Microsoft Download Center, "XML Paper Specification" (URL not confirmed; OpenXPS ECMA-388 covers the same model) | no | FREE | — |
| `ISO 32000-2:2020`, `ISO 32000-2` | Document management - Portable document format - Part 2: PDF 2.0 | 2nd edition (PDF 2.0), 2020. PDF Association publishes a no-cost sponsored copy (Errata Collection 2 bundle); not redistributable | ISO TC 171/SC 2; PDF Association | https://pdfa.org/sponsored-standards/ | no | ISO | — |
| `ISO 32000-1:2008`, `ISO 32000-1`, `ISO 32000` | Document management - Portable document format - Part 1: PDF 1.7 | 1st edition, 2008 (PDF 1.7, compatibility output). Bare `ISO 32000` is used twice in the spec; read as Part 1 or 2 by context, see open issues | ISO; Adobe (public copy) | https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/PDF32000_2008.pdf | no | FREE | — |
| `Adobe Supplement to ISO 32000, BaseVersion 1.7, ExtensionLevel 3`, `Adobe Supplement to ISO 32000` | Adobe Supplement to ISO 32000 (ExtensionLevel 3 superseded; ExtensionLevel 8, AES-256 revision 6, now in ISO 32000-2) | BaseVersion 1.7, ExtensionLevels 3 and 8 | Adobe | https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/ | no | FREE | — |
| `ISO 19005-4:2020` | Document management - Electronic document file format for long-term preservation - Part 4: Use of ISO 32000-2 (PDF/A-4, 4f, 4e) | 1st edition, 2020 | ISO TC 171/SC 2 | https://www.iso.org/standard/74878.html | no | ISO | — |
| `ISO 19005-3:2012` | PDF/A-3: Use of ISO 32000-1 with support for embedded files | 1st edition, 2012 | ISO TC 171/SC 2 | https://www.iso.org/standard/57229.html | no | ISO | — |
| `ISO 19005-2:2011`, `ISO 19005-2` | PDF/A-2: Use of ISO 32000-1 | 1st edition, 2011 | ISO TC 171/SC 2 | https://www.iso.org/standard/50655.html | no | ISO | — |
| `ISO 19005-1:2005`, `ISO 19005-1` | PDF/A-1: Use of PDF 1.4 | 1st edition, 2005 | ISO TC 171/SC 2 | https://www.iso.org/standard/38920.html | no | ISO | — |
| `ISO/IEC 11172-3:1993`, `ISO/IEC 11172-3` | Coding of moving pictures and associated audio for digital storage media at up to about 1,5 Mbit/s - Part 3: Audio (cited only as not at hand) | 1st edition, 1993 | ISO/IEC JTC 1/SC 29 | https://www.iso.org/search.html?q=ISO%2FIEC%2011172-3 | no | ISO | — |
| `ISO 14289-2:2024` | Document management applications - Electronic document file format enhancement for accessibility - Part 2: PDF/UA-2 | 1st edition, 2024 | ISO TC 171/SC 2 | https://www.iso.org/search.html?q=ISO%2014289-2 | no | ISO | — |
| `ISO 14289-1:2014`, `ISO 14289-1` | PDF/UA-1 (Use of ISO 32000-1 for accessibility) | 1st edition, 2014 | ISO TC 171/SC 2 | https://www.iso.org/standard/64599.html | no | ISO | — |
| `Well-Tagged PDF (WTPDF) 1.0`, `WTPDF 1.0` | Well-Tagged PDF (accessibility and reuse conformance) | 1.0 | PDF Association | https://pdfa.org/wtpdf/ | yes | FREE | — |
| `PDF Declarations` | PDF Declarations (XMP `pdfd:declarations`) | Current publication | PDF Association | https://pdfa.org/resource/pdf-declarations/ | no | FREE | — |
| `Matterhorn Protocol 1.1` | The Matterhorn Protocol 1.1 (PDF/UA-1 failure conditions) | 1.1 | PDF Association | https://pdfa.org/resource/the-matterhorn-protocol/ | yes | FREE | — |
| `veraPDF` | veraPDF validation profiles (executable reference for PDF/A and PDF/UA tests) | Latest release | veraPDF Consortium | https://verapdf.org/ | no | OPEN (GPL-3.0 or MPL-2.0 dual license; test tool, not a dependency) | — |
| `ETSI EN 319 142-1` | Electronic Signatures and Trust Infrastructures (ESI); PAdES digital signatures; Part 1: Building blocks and PAdES baseline signatures | Latest version (not pinned; verify at fetch) | ETSI | https://www.etsi.org/standards (search "EN 319 142-1") | no | FREE | — |
| `ETSI EN 319 122-1` | CAdES digital signatures; Part 1: Building blocks and CAdES baseline signatures | Latest version (not pinned) | ETSI | https://www.etsi.org/standards (search "EN 319 122-1") | no | FREE | — |
| `ETSI EN 319 132-1` | XAdES digital signatures; Part 1: Building blocks and XAdES baseline signatures | Latest version (not pinned) | ETSI | https://www.etsi.org/standards (search "EN 319 132-1") | no | FREE | — |
| `ISO 16684-1:2019`, `ISO 16684-1` | Graphic technology - Extensible metadata platform (XMP) - Part 1: Data model, serialization and core properties | 2019 | ISO | https://www.iso.org/search.html?q=ISO%2016684-1 | no | ISO | — |

## 3. Text, Unicode and fonts

Chapters 03, 05, 11, 12, 34. Unicode 17.0 or later is normative; UAX and UTS revisions match the UCD version in use (ADR-0008).

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `Unicode 17.0`, `Unicode Standard`, `The Unicode Standard`, `UCD` | The Unicode Standard, Version 17.0 and the Unicode Character Database, including test files `BidiTest.txt`, `BidiCharacterTest.txt`, `LineBreakTest.txt`, `GraphemeBreakTest.txt`, `WordBreakTest.txt`, `SentenceBreakTest.txt`, `NormalizationTest.txt`, `UnicodeData.txt`, `MathClass.txt` | 17.0.0 or later (the T00.04.01 task text says 16; spec and ADR-0008 say 17.0, see open issues) | Unicode Consortium | https://www.unicode.org/versions/Unicode17.0.0/ ; data https://www.unicode.org/Public/17.0.0/ucd/ ; MathClass.txt (UTR #25) https://www.unicode.org/Public/math/17.0.0/MathClass.txt, pinned in eng/unicode/17.0.0 (SHA-256 9799fa9018e6adea5f5fa0fba3b48b591df2d392268b67edefa8305c3ae9b5f7) | yes | UNI | 111aefab4dfb3a2637f99bf7e83c7fca3923bd9823f42a7d00a40d7f93db6ac2 |
| `UAX #9` | Unicode Bidirectional Algorithm | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr9/ | yes | UNI | 3c281b38800bad85b16bf3a169b8cb693d8a2dbceb60903feb26e68a2659ee8a |
| `UAX #11` | East Asian Width | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr11/ | yes | UNI | 2c60f3da0010870eaa4d9665a4bbae3e473c016c82d27bb508ea075cbf2afa7a |
| `UAX #14` | Unicode Line Breaking Algorithm | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr14/ | yes | UNI | 296df5332aefe695b4951b511288b118bc6a7b43db7fadfd60f6062096acc7c0 |
| `UAX #15` | Unicode Normalization Forms | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr15/ | yes | UNI | efcf19da85342bd87fb93b590975ca422597243f2e19c6cb46e941d0d2d48d73 |
| `UAX #24` | Unicode Script Property | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr24/ | yes | UNI | 009e2e6db21ac136223966d3fb8d146c527e7f7714a22231ad3b812ad7827ded |
| `UAX #29` | Unicode Text Segmentation | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr29/ | yes | UNI | 60fb49ee640a154d9e40468306c6b283edcef73be3af5ede778107b4787bdec8 |
| `UAX #44` | Unicode Character Database | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr44/ | yes | UNI | d951c7cf4f697c238e7a96ab891cf27fdf0b1d94454aa0071a9d5b0d3a0e1ab4 |
| `UAX #50` | Unicode Vertical Text Layout | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr50/ | yes | UNI | e8662f3394d20212beaa1862b505582cee5383c4b502a46966e317967f7bc65e |
| `UTS #51` | Unicode Emoji (including `emoji-test.txt`) | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr51/ | yes | UNI | a12a8c986f50b97c2d82cbdabfe18928ac16375e74b6eb61b54654e132966658 |
| `UTR #53` | Unicode Arabic Mark Rendering | Revision matching UCD 17.0 | Unicode Consortium | https://www.unicode.org/reports/tr53/ | yes | UNI | 32f8d9143306c6900b4d9eb5a36e7bcce892f194f9225413609c1957f3dbc8cf |
| `UTR #25` | Unicode Support for Mathematics | Current report | Unicode Consortium | https://www.unicode.org/reports/tr25/ | yes | UNI | 05a3558212cb9a05e2d0dd55f5e7085315408e2df581c5f12203c7f5acf74865 |
| `Unicode Technical Note #28`, `UTN #28` | UnicodeMath, a Nearly Plain-Text Encoding of Mathematics | Version 3.2 or later | Unicode Consortium | https://www.unicode.org/notes/tn28/ | yes | UNI | 4eeeda2ae6518dad926a7cd769936ccd5c1ff2ea83a290b20c85289ef1d37e1f |
| `Unicode CLDR` | Unicode Common Locale Data Repository | Latest release (compiled into generated tables) | Unicode Consortium | https://cldr.unicode.org/ | yes | UNI | e3fc51e30c0f0d5a7fd4b131976c4932af32e32b53893bbd6dd242fe7f0514b4 |
| `ISO 15924` | Codes for the representation of names of scripts | Current registry (Unicode Consortium is the registration authority) | ISO; Unicode Consortium | https://www.unicode.org/iso15924/ | yes | UNI (registry); ISO (standard text) | 761c52001eb5c9d6d073bca971fb21af585d7b6019ef28dabed6225b3ce9e629 |
| `OpenType Specification`, `OpenType 1.9.1` | OpenType Specification and registries (scripts, language systems, features); tables `cmap`, `GSUB`, `GPOS`, `COLR` v1, `MATH`, `fvar`, `avar`, `gvar`, ... | 1.9.1 or later | Microsoft Typography | https://learn.microsoft.com/en-us/typography/opentype/spec/ | no | FREE | — |
| `ISO/IEC 14496-22` | Information technology - Coding of audio-visual objects - Part 22: Open Font Format (OFF) | Latest edition (spec does not pin; 4th edition 2019 expected, verify) | ISO/IEC JTC 1/SC 29 | https://www.iso.org/search.html?q=ISO%2FIEC%2014496-22 | no | ISO | — |
| `Microsoft Typography script development specifications` | Script development specifications (Arabic, Hebrew, Indic scripts, Khmer, Myanmar, Thai, Lao, Hangul) and "Creating and supporting OpenType fonts for the Universal Shaping Engine" | Current pages | Microsoft Typography | https://learn.microsoft.com/en-us/typography/script-development/ | no | FREE | — |
| `Adobe Technical Note #5176`, `Adobe Technical Note #5177`, `Adobe Technical Note #5014` | Compact Font Format (#5176), Type 2 Charstring Format (#5177), CMap and CIDFont Files Specification (#5014) | As published by Adobe | Adobe | https://adobe-type-tools.github.io/font-tech-notes/ | no | FREE | — |
| `Adobe Technical Note #5116` | Supporting the DCT Filters in PostScript Level 2 (APP14 `Adobe` marker) | As published by Adobe | Adobe | https://www.pdfa.org/norm-refs/5116.DCT_Filter.pdf | no | FREE | — |
| `Adobe Type 1 Font Format` | Adobe Type 1 Font Format | 1990 | Adobe | https://adobe-type-tools.github.io/font-tech-notes/pdfs/T1_SPEC.pdf | no | FREE | — |
| `Adobe Glyph List Specification`, `AGL` | Adobe Glyph List Specification (AGL and AGLFN) | Current repository | Adobe | https://github.com/adobe-type-tools/agl-specification | yes | OPEN (BSD-3-Clause) | 974fbec249a2879cdcbb6ceac9d7e1e402ebf745c7e7bedc8d557cbdfae34703 |
| `W3C WOFF File Format 2.0`, `WOFF 2.0` | WOFF File Format 2.0 | W3C Recommendation, updated 2024-08-08 (original 2018-03-01) | W3C | https://www.w3.org/TR/WOFF2/ | yes | W3C | 65dfdde1efb57bf123526b9c15a4025ecc78158426a28fefdb396ecf4fc26dc8 |
| `W3C WOFF File Format 1.0`, `WOFF 1.0` | WOFF File Format 1.0 | W3C Recommendation, 2012-12-13 | W3C | https://www.w3.org/TR/WOFF/ | yes | W3C | b531d6c117e91e24d930385a983985a694ac03a39002991a2f893837248bbfa0 |
| `Embedded OpenType (EOT) File Format`, `W3C Member Submissions "Embedded OpenType (EOT) File Format"` | Embedded OpenType (EOT) File Format | W3C Member Submission, 2008 | W3C (Monotype submission) | https://www.w3.org/submissions/EOT/ | yes | W3C | c98c579e43df98ee3c24f53aeea4ee12ed60bca7436e607404384fe4cfa1800d |
| `MicroType Express (MTX) Font Format`, `MTX` | MicroType Express (MTX) Font Format | W3C Member Submission, 2008 | W3C (Monotype submission) | https://www.w3.org/submissions/MTX/ | yes | W3C | ede0aab787f7550b55289507efc24d6ef3db1d54acb73342fb91ef28e7b55df4 |
| `W3C CSS Fonts Module Level 4`, `CSS Fonts Module Level 4` | CSS Fonts Module Level 4 | Current publication (Candidate Recommendation or later; chapter 12 §5.2 matching) | W3C | https://www.w3.org/TR/css-fonts-4/ | yes | W3C | de2b9afcc99a2c09be02e55cad04775576b3bee7b24f177d751066d1b88a3199 |
| `W3C CSS Counter Styles Level 3`, `CSS Counter Styles Level 3` | CSS Counter Styles Level 3 | Current publication | W3C | https://www.w3.org/TR/css-counter-styles-3/ | yes | W3C | 7d697581c3eb238c3e8d18bcf0c03aa889380041fa208c8bf06c51dd07be9807 |
| `Ready-made Counter Styles` | Ready-made Counter Styles (W3C Group Note) | Current Group Note | W3C | https://www.w3.org/TR/predefined-counter-styles/ | yes | W3C | ffa240fe72489232b9bddd9fd4959d5d609e6fcea4af6f686af8bc68b11cb214 |
| `Requirements for Japanese Text Layout` | JLREQ (W3C Group Note) | Current Group Note | W3C | https://www.w3.org/TR/jlreq/ | yes | W3C | cfb1def5bf1594d59080a26d8d03c2670bb3116490ab57ef6e131b166a7c832f |
| `Requirements for Chinese Text Layout` | CLREQ (W3C Group Note) | Current Group Note | W3C | https://www.w3.org/TR/clreq/ | yes | W3C | 94fca95d8d2dc1415411bd4666226bd86427a97202535dc17ad6db201f4887fb |
| `Requirements for Hangul Text Layout and Typography` | KLREQ (W3C Group Note) | Current Group Note | W3C | https://www.w3.org/TR/klreq/ | yes | W3C | 7ff48cc05157a5ebe65dd354bb62bdfd9aa151d0edb7bce7ef63460b6b4050f3 |
| `BCP 47`, `IETF BCP 47` | Tags for Identifying Languages (RFC 5646) with Matching of Language Tags (RFC 4647) | BCP 47 = RFC 5646 + RFC 4647 (RFC 3066 is the older form named by `ST_TextLanguageID`) | IETF | https://www.rfc-editor.org/info/bcp47 | yes | IETF | f374f213706cd83945ad63ad561c7ac6e9e8fbbee20080f9add4513fa2e93e23 |

## 4. Images, color, media, 3D and ink

Chapters 14, 15, 25, 27, 28. PNG 3rd edition, EXIF 3.0 and ICC.1:2022 are normative.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `W3C PNG Specification (Third Edition)`, `W3C PNG Specification`, `PNG 3rd edition` | Portable Network Graphics (PNG) Specification | Third Edition, W3C Recommendation 2025 (APNG, cICP, mDCV, cLLI, eXIf). The 2025 date comes from ADR-0008 and was not independently confirmed | W3C | https://www.w3.org/TR/png-3/ | yes | W3C | a3ac82bb9eb8664b93961a2a9ff6def3d70e3a9f63d92721143c1f391d04edec |
| `ISO/IEC 15948:2004`, `ISO/IEC 15948` | Information technology - Computer graphics and image processing - Portable Network Graphics (PNG): Functional specification | 2004 (reading older files; filter types) | ISO/IEC JTC 1/SC 24 | https://www.iso.org/standard/29581.html | no | ISO | — |
| `ITU-T T.81`, `ISO/IEC 10918-1` | Digital compression and coding of continuous-tone still images (JPEG) | 1992 (T.81) / ISO/IEC 10918-1:1994 | ITU-T; ISO/IEC | https://www.itu.int/rec/T-REC-T.81 | no | ISO | — |
| `ITU-T T.871`, `ISO/IEC 10918-5` | JPEG File Interchange Format (JFIF) | T.871 (2011) / ISO/IEC 10918-5:2013 | ITU-T; ISO/IEC | https://www.itu.int/rec/T-REC-T.871 | no | ISO | — |
| `GIF89a Specification` | Graphics Interchange Format, Version 89a | 1990 | CompuServe | https://www.w3.org/Graphics/GIF/spec-gif89a.txt | yes | FREE | c0e48c12e3e91b1e78090caffb1d1ffe8e7d0face4350da675044a9a4be02aa3 |
| `TIFF Revision 6.0` | TIFF Revision 6.0 (with Adobe TIFF Technical Note 2 (2002) and the PageMaker 6.0 TIFF Technical Notes) | 6.0, 1992 | Adobe | https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf | no | FREE | — |
| `BigTIFF` | BigTIFF extension (version 43, 64-bit offsets) | De-facto specification | AWare Systems / LibTIFF | https://www.awaresystems.be/imaging/tiff/bigtiff.html | no | FREE | — |
| `Adobe TIFF Technical Note 2` | Adobe Photoshop TIFF Technical Note 2 | 2002 | Adobe | https://www.awaresystems.be/imaging/tiff/specification/TIFFphotoshop.pdf | no | FREE | — |
| `ITU-T T.4`, `ITU-T T.6` | Group 3 and Group 4 facsimile coding (CCITT MH, MR, MMR) | Current editions | ITU-T | https://www.itu.int/rec/T-REC-T.4 ; https://www.itu.int/rec/T-REC-T.6 | no | ISO | — |
| `ISO/IEC 15444-1`, `ITU-T T.800` | JPEG 2000 image coding system: Core coding system | Latest edition (not pinned) | ISO/IEC; ITU-T | https://www.itu.int/rec/T-REC-T.800 | no | ISO | — |
| `ISO/IEC 14492`, `ITU-T T.88` | JBIG2 bi-level image compression | Latest edition (not pinned) | ISO/IEC; ITU-T | https://www.itu.int/rec/T-REC-T.88 | no | ISO | — |
| `AVIF 1.1` | AV1 Image File Format (AVIF) | 1.1 (P3 decode) | Alliance for Open Media | https://aomediacodec.github.io/av1-avif/ | yes | OPEN (AOM license) | 1978ae12bb4906403c5f4207289eef71aafb7fb77a9dd6234f4978ad5b9846f5 |
| `ISO/IEC 18181-1:2024` | JPEG XL image coding system: Core coding system | 2024 (P3 decode) | ISO/IEC JTC 1/SC 29 | https://www.iso.org/search.html?q=ISO%2FIEC%2018181-1 | no | ISO | — |
| `ISO/IEC 23008-12`, `ITU-T H.265` | High efficiency coding and media delivery - Part 12: Image file format (HEIF); High efficiency video coding | Latest editions (not pinned; P3 decode) | ISO/IEC; ITU-T | https://www.iso.org/search.html?q=ISO%2FIEC%2023008-12 ; https://www.itu.int/rec/T-REC-H.265 | no | ISO | — |
| `CIPA DC-008-2023`, `Exif 3.0`, `Exif 2.32` | Exchangeable image file format for digital still cameras: Exif Version 3.0 (Exif 2.32 and earlier read) | DC-008-2023 (Exif 3.0) | CIPA / JEITA | https://www.cipa.jp/e/std/std-sec.html | no | FREE | — |
| `ICC.1:2022`, `ICC.1:2001-04` | Image technology colour management - Architecture, profile format, and data structure (ICC profile format 4.4); ICC.1:2001-04 (v2.4) and v2.1 for reading and PDF output | ICC.1:2022-05 (v4.4); ICC.1:2001-04 | International Color Consortium | https://www.color.org/specification/ICC.1-2022-05.pdf ; https://www.color.org/icc_specs2.xalter | yes | FREE (ICC permits free use; redistribution of the PDF not stated, confirm before fetching) | aad8e33128635893e38ae780def3b29e661e4541be03cb235c67dd94d558001b |
| `IEC 61966-2-1` | Multimedia systems and equipment - Colour measurement and management - Part 2-1: Default RGB colour space - sRGB | 1999 with Amd 1:2003 | IEC | https://webstore.iec.ch/publication/6169 | no | ISO | — |
| `CIE 15:2018` | CIE 15: Colorimetry | 4th edition, 2018 | CIE | https://cie.co.at/publications/colorimetry-4th-edition | no | PAID | — |
| `ISO/CIE 11664-4:2019`, `ISO/CIE 11664-6:2022` | Colorimetry - Part 4: CIE 1976 L*a*b* colour space; Part 6: CIEDE2000 colour-difference formula | 2019 and 2022 | ISO; CIE | https://www.iso.org/search.html?q=ISO%2FCIE%2011664 | no | ISO | — |
| `ITU-R BT.601`, `ITU-R BT.709`, `ITU-R BT.709-6` | Studio encoding parameters of digital television (BT.601); Parameter values for HDTV (BT.709-6) | BT.601-7; BT.709-6 | ITU-R | https://www.itu.int/rec/R-REC-BT.601 ; https://www.itu.int/rec/R-REC-BT.709 | no | ISO | — |
| `ITU-R BT.2100`, `Report ITU-R BT.2390` | Image parameter values for HDR television (PQ and HLG); High dynamic range television for production and international programme exchange | Current versions | ITU-R | https://www.itu.int/rec/R-REC-BT.2100 ; https://www.itu.int/pub/R-REP-BT.2390 | no | ISO | — |
| `SMPTE ST 2086` | Mastering Display Color Volume Metadata Supporting High Luminance and Wide Color Gamut Images | Current version | SMPTE | https://www.smpte.org/ (standards catalogue) | no | PAID | — |
| `CTA-861.3` | HDR Static Metadata Extensions (content light level) | CTA-861.3 (now part of CTA-861-I and later) | CTA | https://shop.cta.tech/ | no | PAID | — |
| `IEEE 1180-1990` | IEEE Standard Specifications for the Implementations of 8 by 8 Inverse Discrete Cosine Transform | 1990 (withdrawn; accuracy test still used) | IEEE | https://standards.ieee.org/ | no | PAID | — |
| `glTF 2.0`, `ISO/IEC 12113:2022` | glTF 2.0 (including the GLB binary container) | ISO/IEC 12113:2022 (Khronos glTF 2.0 specification) | Khronos Group; ISO/IEC | https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html | yes | OPEN (Khronos spec text is CC BY 4.0; ISO text: ISO) | ec2d7b87419b0591686c636abe2acfba78b6f1f0ddea3d7451ed763e0174290f |
| `ISO/IEC 14496-12:2022`, `ISO/IEC 14496-12` | Coding of audio-visual objects - Part 12: ISO base media file format | 2022 (media probing) | ISO/IEC JTC 1/SC 29 | https://www.iso.org/search.html?q=ISO%2FIEC%2014496-12 | no | ISO | — |
| `W3C Ink Markup Language (InkML)`, `InkML`, `W3C InkML` | Ink Markup Language (InkML) | W3C Recommendation, 2011-09-20 | W3C | https://www.w3.org/TR/InkML/ | yes | W3C | 54a60388006bfe6336cf90517906c4732e41bdcdf18f6255e82a05ddb87ca15c |
| `W3C WebVTT`, `WebVTT` | WebVTT: The Web Video Text Tracks Format | Current publication (Candidate Recommendation) | W3C | https://www.w3.org/TR/webvtt1/ | yes | W3C | 1fd10e09adc72c7545671eadec72282124699b5192d3dff9028020dfa785d154 |
| `ISO/IEC 19566-5` | JPEG systems - Part 5: JPEG universal metadata box format (JUMBF), as referenced by C2PA | Latest edition (not pinned) | ISO/IEC JTC 1/SC 29 | https://www.iso.org/search.html?q=ISO%2FIEC%2019566-5 | no | ISO | — |
| `RIFF (WAVE, AVI), ASF, MPEG audio frame headers` | Container and frame-header formats probed by the media Enhancement (chapter 15) | Not pinned; container headers only | Various (Microsoft, MPEG) | — | no | FREE | — |

## 5. Vector, web, markup and XML standards

Chapters 03, 04, 06, 09, 10, 14, 19, 20, 29, 30, 31, 36. SVG 1.1 Second Edition is the baseline; SVG 2 is input-only and informative.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `SVG 1.1 (Second Edition)`, `W3C SVG 1.1`, `SVG 1.1 Second Edition`, `SVG 1.1` | Scalable Vector Graphics (SVG) 1.1 (Second Edition) | W3C Recommendation, 2011-08-16 | W3C | https://www.w3.org/TR/SVG11/ | yes | W3C | c558313b7129c2c6b75aacd282cc28a6c3e2f61d36b7fdd8cb02452330e1f1a9 |
| `SVG 2`, `W3C SVG 2` | Scalable Vector Graphics (SVG) 2 | Candidate Recommendation (2018 and later drafts). Informative input features; chapter 29 calls it normative for the `Svg2` profile, see open issues | W3C | https://www.w3.org/TR/SVG2/ | yes | W3C | 14b38cf71a2e49bbb9e5671580e42ffe36ba1602c2737b7ad5b1c95825d0d225 |
| `W3C Compositing and Blending Level 1`, `Compositing and Blending Level 1`, `W3C Compositing Level 1` | Compositing and Blending Level 1 | W3C Candidate Recommendation (stable since 2015; the spec cites no date) | W3C | https://www.w3.org/TR/compositing-1/ | yes | W3C | 0fb91119308e706a5e4df368a91fa3b43cd5fe8cd8f192418b2df0a30ba8a62b |
| `W3C Filter Effects Module Level 1`, `Filter Effects Module Level 1` | Filter Effects Module Level 1 | Current publication | W3C | https://www.w3.org/TR/filter-effects-1/ | yes | W3C | b73408da406802d4aa405c8ab1c0591732ff1403bae74f7267d53dc74b0dfb3d |
| `W3C CSS Masking Module Level 1`, `CSS Masking Module Level 1`, `CSS Masking Level 1` | CSS Masking Module Level 1 | Current publication | W3C | https://www.w3.org/TR/css-masking-1/ | yes | W3C | 79ff953b47472ae5bc1eace14c0c470d7bd75d128e933806c97c50b640194671 |
| `W3C CSS Color Module Level 4`, `CSS Color Module Level 4` | CSS Color Module Level 4 | Current publication | W3C | https://www.w3.org/TR/css-color-4/ | yes | W3C | 88108875a4ae288f165ed171be3523b939e5d376e56a4eb0923263aede5e2d31 |
| `CSS 2.1` | Cascading Style Sheets Level 2 Revision 1 (CSS 2.1) Specification, §6.4.3 specificity | W3C Recommendation, 2011-06-07 | W3C | https://www.w3.org/TR/CSS21/ | yes | W3C | 1e43327015ed94d3e6a3bb5b3948dc5e56f54ed76cfd2ef4918ad8f8ca86c5dd |
| `Selectors Level 3` | Selectors Level 3 | W3C Recommendation, 2018-11-06 | W3C | https://www.w3.org/TR/selectors-3/ | yes | W3C | a30f0c0bd31b599b3163f8759b66536b7cc274fdc0b27e14046122afe3418183 |
| `CSS Style Attributes` | CSS Style Attributes | W3C Recommendation, 2013-11-07 | W3C | https://www.w3.org/TR/css-style-attr/ | yes | W3C | 711c9a43978ff186225d21d7a7bff580037bc032ba70a7ba33c4fab16e396746 |
| `CSS Syntax Module Level 3` | CSS Syntax Module Level 3 | Current publication | W3C | https://www.w3.org/TR/css-syntax-3/ | yes | W3C | 8dc3adcc2b4e8fd8fa73c0be85cec67f006874ab42010cdf4528af4aa83f2878 |
| `CSS Values and Units Level 4` | CSS Values and Units Module Level 4 | Current publication | W3C | https://www.w3.org/TR/css-values-4/ | yes | W3C | 7b6b68c34d00d7f6945e66e4e2efa913266299f597d5825393cae85dac1cc78c |
| `CSS Text Module Level 3` | CSS Text Module Level 3 | Current publication | W3C | https://www.w3.org/TR/css-text-3/ | yes | W3C | 17c26f1b41455947f106dac81736944b12da328ee4892c7c5b601f5b65ced55a |
| `CSS Text Decoration Module Level 3` | CSS Text Decoration Module Level 3 | Current publication | W3C | https://www.w3.org/TR/css-text-decor-3/ | yes | W3C | feebf9327271a19fdffe0d6e70fb8d01e3f3c1fca78abd3b7f223646ac3b6b95 |
| `CSS Lists and Counters Module Level 3` | CSS Lists and Counters Module Level 3 | Current publication | W3C | https://www.w3.org/TR/css-lists-3/ | yes | W3C | f898eb5b58818862a598d23d225da2ca3a58396b7bb32c9515c2cc8e31470ccf |
| `CSS Writing Modes Level 4` | CSS Writing Modes Level 4 | Current publication | W3C | https://www.w3.org/TR/css-writing-modes-4/ | yes | W3C | 30a59de49343d984c8570e2c1a5fa5bda511dda4f2e83841c862caa99d155fcd |
| `Media Queries Level 5` | Media Queries Level 5 (`prefers-reduced-motion`) | Current publication | W3C | https://www.w3.org/TR/mediaqueries-5/ | yes | W3C | 9e761f96f6a9935591264b470bdf5e4c1b5b15874c376b9de70e670171671c95 |
| `Web Animations Level 1` | Web Animations | Current publication | W3C | https://www.w3.org/TR/web-animations-1/ | yes | W3C | e814a799ef2442a6c2f5bb783307080054441215ae75921349c018aaef3a2e55 |
| `Content Security Policy Level 3` | Content Security Policy Level 3 | Current publication | W3C | https://www.w3.org/TR/CSP3/ | yes | W3C | bd6d0d5b3c1ce75910dbe29e9ac3ca848488fdce19208a8ae06382781b8bf252 |
| `CSS Transforms Module Level 1`, `CSS Animations Level 1` | CSS Transforms Module Level 1; CSS Animations Level 1 (chapter 30) | Current publications | W3C | https://www.w3.org/TR/css-transforms-1/ ; https://www.w3.org/TR/css-animations-1/ | yes | W3C | 4672e86844bfbe7af670c6702e873a36aee5a925d7fa30f374b79e88a1e18351 |
| `W3C MathML Core`, `MathML Core` | MathML Core | Latest published version (W3C Candidate Recommendation Snapshot or Recommendation) | W3C | https://www.w3.org/TR/mathml-core/ | yes | W3C | f61ebea74ba54c489646e6969983ef977f448c26602edff75ec4e3ba77216373 |
| `W3C MathML 4`, `MathML 4` | Mathematical Markup Language (MathML) Version 4.0 | Working Draft; cited only once a W3C Recommendation (chapter 19) | W3C | https://www.w3.org/TR/mathml4/ | yes | W3C | 899c623488751b6d2e4cf8f7fd5b91b321c3c867994159258ce248f4fa239d59 |
| `W3C MathML 3.0`, `MathML 3` | Mathematical Markup Language (MathML) Version 3.0, Second Edition | W3C Recommendation, 2014-04-10 (import and ODF formula reference) | W3C | https://www.w3.org/TR/MathML3/ | yes | W3C | e6693bdffd95e695f5d642de563de9bcfb9aab8f7653ba02f54fac8c14f31e00 |
| `XML Entity Definitions for Characters` | XML Entity Definitions for Characters | W3C Recommendation, latest edition (2023) | W3C | https://www.w3.org/TR/xml-entity-names/ | yes | W3C | 1b9ecb15ff622410028ad20e8c5bd948fa4c87bdf2ab97b185b55ad63e637457 |
| `WHATWG HTML Living Standard`, `WHATWG HTML` | HTML Living Standard (including §9.2 server-sent events, §13 parsing) | Living; snapshot date recorded at fetch | WHATWG | https://html.spec.whatwg.org/ | yes | WHATWG | f16cfe8ad49c888a41c812a9321636c0f4585c2a2e14818f455a9440289a172f |
| `WHATWG Encoding Standard` | Encoding Standard | Living | WHATWG | https://encoding.spec.whatwg.org/ | yes | WHATWG | 1df1dbbe0682021e71d0b01a582ee461da74587862cf37a679a244b8defdb707 |
| `WHATWG URL Standard` | URL Standard | Living | WHATWG | https://url.spec.whatwg.org/ | yes | WHATWG | 1d7a626300d39ba08079d9a9dc2eee65874147d28eea45b03ac153db414b524e |
| `WHATWG Fetch Standard` | Fetch Standard (`data:` URL processor) | Living | WHATWG | https://fetch.spec.whatwg.org/ | yes | WHATWG | 56b72e24743dc26ff83974485a7fc4dc44f39b68397eae403320ea8cfcfd06fe |
| `WAI-ARIA 1.2` | Accessible Rich Internet Applications (WAI-ARIA) 1.2 | W3C Recommendation, 2023-06-06 | W3C | https://www.w3.org/TR/wai-aria-1.2/ | yes | W3C | c0fea16fc747779569ab754d2d25bca3e2b7e8a673b8ef5362aeb9ebc73a4849 |
| `WAI-ARIA Graphics Module 1.0` | WAI-ARIA Graphics Module 1.0 | W3C Recommendation, 2018 | W3C | https://www.w3.org/TR/graphics-aria-1.0/ | yes | W3C | 2b1219a68541135dc717f552ec33fe36fe4e89e3f27ec3b5a6e1f5df84969664 |
| `SVG Accessibility API Mappings` | SVG Accessibility API Mappings (SVG-AAM) 1.0 | Current publication | W3C | https://www.w3.org/TR/svg-aam-1.0/ | yes | W3C | 3f1d405f1a16c81d82ad770c59074151f5d2bfcb8bc65a6d3cc2f9e3a2c8c5ac |
| `WAI-ARIA Authoring Practices Guide` | WAI-ARIA Authoring Practices Guide (carousel pattern) | Current version | W3C | https://www.w3.org/WAI/ARIA/apg/ | no | W3C | — |
| `W3C XML 1.0 Fifth Edition`, `XML 1.0 Fifth Edition` | Extensible Markup Language (XML) 1.0 (Fifth Edition) | W3C Recommendation, 2008-11-26 | W3C | https://www.w3.org/TR/xml/ | yes | W3C | f58a4b9e1e5b8bac13fb55c4e5c7c8c5e2c176aa45ee68e2f1ab2498511927ec |
| `Namespaces in XML 1.0 Third Edition` | Namespaces in XML 1.0 (Third Edition) | W3C Recommendation, 2009-12-08 | W3C | https://www.w3.org/TR/xml-names/ | yes | W3C | b4a649e5fdab9852d68eca21442481599164949bcdee5549f2ec7e38fb3cd3a8 |
| `W3C XML Schema Definition Language (XSD) 1.1 Part 2` | W3C XML Schema Definition Language (XSD) 1.1 Part 2: Datatypes | W3C Recommendation, 2012-04-05 | W3C | https://www.w3.org/TR/xmlschema11-2/ | yes | W3C | cc2ae20cdeab02600c73fd13f1cc31dbbdd61f62aa455026fa84388b540443b8 |
| `W3C Date and Time Formats`, `W3CDTF` | Date and Time Formats (W3CDTF profile of ISO 8601) | W3C Note, 1997-09-15 | W3C | https://www.w3.org/TR/NOTE-datetime | yes | W3C | 8649e74e6960d732dbff7dc56fc16c71b7df0abbd7e58841f29767974c70f1cc |
| `W3C SMIL 3.0`, `SMIL 3.0` | Synchronized Multimedia Integration Language (SMIL 3.0) | W3C Recommendation, 2008-12-01 | W3C | https://www.w3.org/TR/SMIL3/ | yes | W3C | 25febdae1f03498cb4c92e1938e4d2c59ca855b9b2f726d43659598004e37698 |
| `W3C SMIL Animation`, `SMIL Animation` | SMIL Animation | W3C Recommendation, 2001-09-04 | W3C | https://www.w3.org/TR/smil-animation/ | yes | W3C | 6753f320784df517b0d149752071cc4bb581a6d9194e928ef2e4171b6ec1519e |
| `XLink 1.0` | XML Linking Language (XLink) Version 1.0 | W3C Recommendation, 2001-06-27 | W3C | https://www.w3.org/TR/xlink/ | yes | W3C | 9088c069884a5426c93ec5e56ee43e0e77027f32b4f5cad3144358c24b68fbb6 |
| `XSL 1.1` | Extensible Stylesheet Language (XSL) Version 1.1 (`fo:` attributes) | W3C Recommendation, 2006-12-05 | W3C | https://www.w3.org/TR/xsl11/ | yes | W3C | cbb229a38c7114b9c3647893a6ed28c02070d68f44f90dff1819916823802d2b |
| `DCMI Metadata Terms`, `Dublin Core` | DCMI Metadata Terms | Current release | DCMI | https://www.dublincore.org/specifications/dublin-core/dcmi-terms/ | yes | OPEN (CC BY 4.0) | a3b82c11ea92974e848bfe586d083549236ffcc2eada7ae7cf97c0e0fd5456c0 |
| `CommonMark Spec 0.31.2`, `CommonMark` | CommonMark Spec | 0.31.2 | CommonMark | https://spec.commonmark.org/0.31.2/ | yes | OPEN (CC BY-SA 4.0) | c85f56cc2101f761cc94215c677cd2c7c1ecca9c47be016479fdfe718af60f0d |
| `GitHub Flavored Markdown Spec`, `GFM` | GitHub Flavored Markdown Spec | Current version (based on CommonMark 0.29 or later) | GitHub | https://github.github.com/gfm/ | yes | OPEN (CC BY-SA 4.0) | b153d814fdfc8624bb6da7449162c1cd707a637f7d1c1b636eb44b9cf63fa220 |
| `W3C XML Signature Syntax and Processing Version 1.1`, `XML-DSig 1.1` | XML Signature Syntax and Processing Version 1.1 | W3C Recommendation, 2013-04-11 | W3C | https://www.w3.org/TR/xmldsig-core1/ | yes | W3C | 4924a334deb880e7e18b54cd6db037aa6b4d0186e626a26d636c124f8a2e07a3 |
| `Canonical XML 1.0`, `Canonical XML 1.1`, `W3C Canonical XML Version 1.1` | Canonical XML Version 1.0 (2001) and Version 1.1 (2008) | 1.0 and 1.1 | W3C | https://www.w3.org/TR/xml-c14n/ ; https://www.w3.org/TR/xml-c14n11/ | yes | W3C | d91a016ac03391255c64bd5f90035b292f1ee97c3ad4076ea8b33ef11fd9673f |
| `Exclusive XML Canonicalization 1.0`, `Exclusive XML Canonicalization` | Exclusive XML Canonicalization Version 1.0 | W3C Recommendation, 2002-07-18 | W3C | https://www.w3.org/TR/xml-exc-c14n/ | yes | W3C | 10b1ec71542db546b311a3e600589339505b9099bc60affafa4204ece31807e3 |
| `W3C XML Encryption Syntax and Processing 1.0 and 1.1`, `XML Encryption` | XML Encryption Syntax and Processing Version 1.0 and 1.1 | 1.0 (2002) and 1.1 (2013) | W3C | https://www.w3.org/TR/xmlenc-core1/ | yes | W3C | 40e83298cc2e53c565bebf8b8345c14edabea77d56a3a3698ca438730afec1ce |

## 6. Cryptography, security and signatures (non-RFC)

Chapters 23, 27, 32, 33.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `FIPS 197` | Advanced Encryption Standard (AES) | FIPS 197 (updated 2023-05-09) | NIST | https://csrc.nist.gov/pubs/fips/197/final | yes | NIST | 3f5e2f05abb1f2b1c3f9407cf1e79bea8bb4b8cb169f8810e062b5e8d8f9c8c3 |
| `FIPS 180-4` | Secure Hash Standard (SHS) | FIPS 180-4 (2015) | NIST | https://csrc.nist.gov/pubs/fips/180-4/final | yes | NIST | 0f46f83a9ffabdc6f5a52a68ce2a87b132a59d7b10e83cccc6f6c1b7d0142602 |
| `FIPS 186-5` | Digital Signature Standard (DSS) | FIPS 186-5 (2023) | NIST | https://csrc.nist.gov/pubs/fips/186-5/final | yes | NIST | 6d8352dd3af1639f64570936667b09bab1709e35ce6609418cea0b0ab5a7e591 |
| `PKWARE .ZIP File Format Specification (APPNOTE.TXT) 6.3.10`, `PKWARE APPNOTE`, `APPNOTE` | .ZIP File Format Specification | 6.3.10 (2022) | PKWARE | https://pkware.cachefly.net/webdocs/casestudies/APPNOTE.TXT | yes | FREE (freely published by PKWARE; redistribution not stated, so cache only) | 1a61ac9c3efe22a15866d8be4f15cdc62aa39369b08ff0ec1b242394cc72e1ae |
| `Microsoft STRIDE` | STRIDE threat classification | Not versioned | Microsoft | https://learn.microsoft.com/en-us/azure/security/develop/threat-modeling-tool-threats | no | FREE | — |
| `MITRE CWE` | Common Weakness Enumeration | Latest version | MITRE | https://cwe.mitre.org/ | no | OPEN (CWE Terms of Use, free) | — |

## 7. IETF RFCs

Cited across chapters 04-07, 11, 12, 14, 16, 23, 27, 30-32, 34, 36, 38-41. Every RFC is published by the IETF at `https://www.rfc-editor.org/info/rfcNNNN` and may be copied unmodified (License IETF, Fetch yes). BCP 47 is in section 3.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `RFC 1320` | The MD4 Message-Digest Algorithm (identifiers only, never security) | 1992 | IETF | https://www.rfc-editor.org/info/rfc1320 | yes | IETF | 084b0edc5a127c9476f37ff2ba27e28f33ab64acde9cb7fb95e12e37a105a954 |
| `RFC 1321` | The MD5 Message-Digest Algorithm | 1992 | IETF | https://www.rfc-editor.org/info/rfc1321 | yes | IETF | eca0006258dee3b7bef5e148153966709a605928c6eda481ea70b46487aed5d1 |
| `RFC 1950` | ZLIB Compressed Data Format Specification version 3.3 | 1996 | IETF | https://www.rfc-editor.org/info/rfc1950 | yes | IETF | 97e58a2a63f445a3be77c923903d14c240fabe2a4ee895cf966b7fda772026e6 |
| `RFC 1951` | DEFLATE Compressed Data Format Specification version 1.3 | 1996 | IETF | https://www.rfc-editor.org/info/rfc1951 | yes | IETF | f3d8bfc119f977626cbe49db8a304ad5f807dcd5d2985e6e5a5f89b2a85e57df |
| `RFC 1952` | GZIP file format specification version 4.3 | 1996 | IETF | https://www.rfc-editor.org/info/rfc1952 | yes | IETF | b52a9642bb9d665ab7ff52ad8ab15d958136d242384f06aa731c3c73e8ee02cc |
| `RFC 2104` | HMAC: Keyed-Hashing for Message Authentication | 1997 | IETF | https://www.rfc-editor.org/info/rfc2104 | yes | IETF | c367d3b571f96fbf77c4bea845ecf0aa35fd4c3d78fb02c8322b4913de0955d1 |
| `RFC 2119` | Key words for use in RFCs to Indicate Requirement Levels | 1997 (BCP 14; the RFC 8174 update is not cited) | IETF | https://www.rfc-editor.org/info/rfc2119 | yes | IETF | 48d83de8ec97cc130b7fe609274c8d03e5a347cc16b80c7cb53c40b07ba04b24 |
| `RFC 2397` | The "data" URL scheme | 1998 | IETF | https://www.rfc-editor.org/info/rfc2397 | yes | IETF | c50cb5912bbb3deceb6fe3e3859a64513998b499c261e27855c9b776bcdd07ec |
| `RFC 3066` | Tags for the Identification of Languages (obsolete; named by `ST_TextLanguageID`) | 2001 | IETF | https://www.rfc-editor.org/info/rfc3066 | yes | IETF | 6068a34c2f4cbbb92358ab82430f0de72212577f77f13c958c91f589b6ba8d26 |
| `RFC 3161`, `RFC3161` | Internet X.509 PKI Time-Stamp Protocol (TSP) | 2001 | IETF | https://www.rfc-editor.org/info/rfc3161 | yes | IETF | 619e6fbb720e5f2c3b342c601f5c51d0e1b3c7ea2e9760a52f09797a68ee0d1e |
| `RFC 3339` | Date and Time on the Internet: Timestamps | 2002 | IETF | https://www.rfc-editor.org/info/rfc3339 | yes | IETF | 01d706212d94ae28822682d33e5143edcf01ee197233151e4e734b43990c4d1b |
| `RFC 3986` | Uniform Resource Identifier (URI): Generic Syntax | 2005 (STD 66) | IETF | https://www.rfc-editor.org/info/rfc3986 | yes | IETF | 31bfcaad30d498f375e7969e824520be1b9c4eff1e266c02d4db832f58ce07bc |
| `RFC 3987` | Internationalized Resource Identifiers (IRIs) | 2005 | IETF | https://www.rfc-editor.org/info/rfc3987 | yes | IETF | 30c2b8f1c0b3e4be915ec93a10c8762f20e4465ff9f1a2b70fc17bf1738f614c |
| `RFC 4013` | SASLprep: Stringprep Profile for User Names and Passwords | 2005 | IETF | https://www.rfc-editor.org/info/rfc4013 | yes | IETF | 4be56d5320289f8d51950fab2c663f35ec4539a3abaf921d247963268279c245 |
| `RFC 4180` | Common Format and MIME Type for CSV Files | 2005 | IETF | https://www.rfc-editor.org/info/rfc4180 | yes | IETF | 0132e7e9931d295919839697386ec5b2b08b2b01c001ae62f5e5b4e7046caadb |
| `RFC 4647` | Matching of Language Tags | 2006 (BCP 47 part) | IETF | https://www.rfc-editor.org/info/rfc4647 | yes | IETF | e0e69e2d8b00890c7b230a9357ffdd50399716f8047cb112fc1c39fa4472688e |
| `RFC 4648` | The Base16, Base32, and Base64 Data Encodings | 2006 | IETF | https://www.rfc-editor.org/info/rfc4648 | yes | IETF | f02005b2a5671dcf5e9711a92a99ff9e19be683e06a7939717cd8c1ac958f207 |
| `RFC 5035` | Enhanced Security Services (ESS) Update: Adding CertID Algorithm Agility | 2007 | IETF | https://www.rfc-editor.org/info/rfc5035 | yes | IETF | 1b683e5be85b99693f8a378ab40c586023c96b52d0fcd0096d476cc581a92a99 |
| `RFC 5280` | Internet X.509 PKI Certificate and CRL Profile | 2008 | IETF | https://www.rfc-editor.org/info/rfc5280 | yes | IETF | 7df7a07d3df6ba76d6b60b85769937fb2579811b1f87edacf9e869e7288c22f6 |
| `RFC 5646` | Tags for Identifying Languages | 2009 (BCP 47 part) | IETF | https://www.rfc-editor.org/info/rfc5646 | yes | IETF | efe3cf81b2c97cb94996a1bba0d72f7551d29d2fecbafb99e3267f9d5541402a |
| `RFC 5652` | Cryptographic Message Syntax (CMS) | 2009 (STD 70) | IETF | https://www.rfc-editor.org/info/rfc5652 | yes | IETF | 1e3a459c19ba1fa3f4b16e4e762fe6c090d1ccd806975d09ca6c4f5f5497c20f |
| `RFC 6068` | The 'mailto' URI Scheme | 2010 | IETF | https://www.rfc-editor.org/info/rfc6068 | yes | IETF | 330505fcb618a43cfd7dea235d80af4cc6bdad07051d2e9d03a0b63c2f253721 |
| `RFC 6454` | The Web Origin Concept | 2011 | IETF | https://www.rfc-editor.org/info/rfc6454 | yes | IETF | 94679ce379d6a75ec750420eede69ba0057f897cdda13ef434c660713b25e677 |
| `RFC 6838` | Media Type Specifications and Registration Procedures | 2013 (BCP 13) | IETF | https://www.rfc-editor.org/info/rfc6838 | yes | IETF | d30f0af8efbed2f731af4f445dc87fb71db7f611f2df48df73e85fd1a800187c |
| `RFC 6901` | JavaScript Object Notation (JSON) Pointer | 2013 | IETF | https://www.rfc-editor.org/info/rfc6901 | yes | IETF | b931a85eb8312da7b47ef397faf2caaa227031646af7b3fb930cd2cfd3770ea8 |
| `RFC 6902` | JavaScript Object Notation (JSON) Patch | 2013 | IETF | https://www.rfc-editor.org/info/rfc6902 | yes | IETF | 85492ce47d6bcda739c0aee6dc2a80270483ae142aae0b6fc675734d8aaae6a3 |
| `RFC 6979` | Deterministic Usage of the Digital Signature Algorithm (DSA) and Elliptic Curve DSA (ECDSA) | 2013 | IETF | https://www.rfc-editor.org/info/rfc6979 | yes | IETF | 986f9b67c80bf668c92cadda480a228b5dd6f8a087b67ac7544daa3c5a9b61c7 |
| `RFC 7517` | JSON Web Key (JWK) | 2015 | IETF | https://www.rfc-editor.org/info/rfc7517 | yes | IETF | fc4e2f24fcfebdd60b1e94f65b6fb07aa371a574f9793c9d1d49ba13875ebe4a |
| `RFC 7519` | JSON Web Token (JWT) | 2015 | IETF | https://www.rfc-editor.org/info/rfc7519 | yes | IETF | 78660b0bade1cf036d1374bd62f769ab9fce8baa765fdf59c14c034364eeb9c9 |
| `RFC 7636` | Proof Key for Code Exchange by OAuth Public Clients (PKCE) | 2015 | IETF | https://www.rfc-editor.org/info/rfc7636 | yes | IETF | 54308c5447683dc11b60be0a02956a300b6e37bb250a90a0fd83a6d2d73d5e93 |
| `RFC 7763` | The text/markdown Media Type | 2016 | IETF | https://www.rfc-editor.org/info/rfc7763 | yes | IETF | 1e8ca2aab13776742686e0addfefbac3f140495d5612204d439692fa3175afc2 |
| `RFC 7764` | Guidance on Markdown: Design Philosophies, Stability Strategies, and Select Registrations | 2016 | IETF | https://www.rfc-editor.org/info/rfc7764 | yes | IETF | e0cbc01cf75a6764ee8b2d770f020d71e5130a827d0bb2bce7862bb18ba16a6f |
| `RFC 7932` | Brotli Compressed Data Format | 2016 | IETF | https://www.rfc-editor.org/info/rfc7932 | yes | IETF | 5b284c80b2e380263b348d87a2eed2b2df8bc87ebbd583322e92ce5f0437b0c0 |
| `RFC 8017` | PKCS #1: RSA Cryptography Specifications Version 2.2 | 2016 | IETF | https://www.rfc-editor.org/info/rfc8017 | yes | IETF | dd85ff86418569c5ed6f5e0ac05565af75623629e889b3078d3789058a03b4ab |
| `RFC 8018` | PKCS #5: Password-Based Cryptography Specification Version 2.1 | 2017 | IETF | https://www.rfc-editor.org/info/rfc8018 | yes | IETF | 6aa64b0df62080bf71454800e3e69c5f2e11fdd01602fd8d707672e54780c403 |
| `RFC 8089` | The "file" URI Scheme | 2017 | IETF | https://www.rfc-editor.org/info/rfc8089 | yes | IETF | e77461a259c836f5d026ae7a8d4f77bef3091226d3769f09d2d524888091d18d |
| `RFC 8259` | The JavaScript Object Notation (JSON) Data Interchange Format | 2017 (STD 90) | IETF | https://www.rfc-editor.org/info/rfc8259 | yes | IETF | c4fbd3b9d170f664789264484b09e193518cc2e10aeb42771fc6f20410c65dd0 |
| `RFC 8414` | OAuth 2.0 Authorization Server Metadata | 2018 | IETF | https://www.rfc-editor.org/info/rfc8414 | yes | IETF | a9792406721b054de3ae54b75fe57778464fc770466e37e0d16fbacbb824bcae |
| `RFC 8707` | Resource Indicators for OAuth 2.0 | 2020 | IETF | https://www.rfc-editor.org/info/rfc8707 | yes | IETF | 715a858825ba2319acd774044366c01f8c9e70e00225e31176798bf28490bc7b |
| `RFC 8785` | JSON Canonicalization Scheme (JCS) | 2020 | IETF | https://www.rfc-editor.org/info/rfc8785 | yes | IETF | f6cc37b82412ccd0b087c4403ddadb7dcaee3311bd5bbf44c99d6bf81aa1dd53 |
| `RFC 8949` | Concise Binary Object Representation (CBOR) | 2020 (STD 94) | IETF | https://www.rfc-editor.org/info/rfc8949 | yes | IETF | 26be72702fd318bc4454e32a0b87ac7fe3f6f989a098182540b0025c179d89f1 |
| `RFC 9052`, `RFC 9053` | CBOR Object Signing and Encryption (COSE): Structures and Process (9052) and Initial Algorithms (9053) | 2022 | IETF | https://www.rfc-editor.org/info/rfc9052 ; https://www.rfc-editor.org/info/rfc9053 | yes | IETF | b9f34d94b393581fbb6cee178bd66a51c65d0ad94ad9b17427588aed598d43f5 |
| `RFC 9106` | Argon2 Memory-Hard Function for Password Hashing and Proof-of-Work Applications | 2021 | IETF | https://www.rfc-editor.org/info/rfc9106 | yes | IETF | a4207b9f977f596a703f5a9a8615dae0fdfa016ceef4a747891cf3cd038e59be |
| `RFC 9110` | HTTP Semantics | 2022 (STD 97) | IETF | https://www.rfc-editor.org/info/rfc9110 | yes | IETF | f236d02524046bfe7b42b310a3dffe9098c34b7d2f8b3f36c672ae98af7e6268 |
| `RFC 9231` | Additional XML Security Uniform Resource Identifiers (URIs) | 2022 | IETF | https://www.rfc-editor.org/info/rfc9231 | yes | IETF | 61252fb4948d05d0f8c86c1452c2cdea38f07b03a1ac02156363e5606de96de6 |
| `RFC 9457` | Problem Details for HTTP APIs | 2023 | IETF | https://www.rfc-editor.org/info/rfc9457 | yes | IETF | fff4d8c477001e1165fb0b82e3f07546642b865bdff4424ecf8763e3d233a966 |
| `RFC 9562` | Universally Unique IDentifiers (UUIDs) | 2024 | IETF | https://www.rfc-editor.org/info/rfc9562 | yes | IETF | d843a62e3530c00595f5166d17b7df43581c2392721e7ef8d6ffd563e2b5fe4c |
| `RFC 9580` | OpenPGP | 2024 | IETF | https://www.rfc-editor.org/info/rfc9580 | yes | IETF | 8d4b771abfc121bc264dec3bef2502f50ce9820230364d7bef7fe01f817e143a |
| `RFC 9649` | WebP Image Format | 2024 | IETF | https://www.rfc-editor.org/info/rfc9649 | yes | IETF | 411da3a7ff39c8f031910e00a846769fdeca3a1906aa4b3c022e2ac18d1cdf8d |
| `RFC 9728` | OAuth 2.0 Protected Resource Metadata | 2025 | IETF | https://www.rfc-editor.org/info/rfc9728 | yes | IETF | 877c58b66ecbe864003c30fcf1fc0fe8a4ccad42ab3a000c68a131cac7d24ab0 |
| `OAuth 2.1` | The OAuth 2.1 Authorization Framework | IETF Internet-Draft `draft-ietf-oauth-v2-1` (not yet an RFC; cited as such in chapters 39 and 41) | IETF | https://datatracker.ietf.org/doc/draft-ietf-oauth-v2-1/ | no | IETF | — |

## 8. AI, agents and protocols

Chapters 38-41, ADR-0008, ADR-0010.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `Model Context Protocol`, `MCP revision 2026-07-28`, `MCP 2026-07-28` | Model Context Protocol specification | Revision 2026-07-28 (stateless; `server/discover`). Revisions 2025-11-25 and earlier only through the legacy handshake (FR-AIS-126) | Model Context Protocol project (Agentic AI Foundation) | https://modelcontextprotocol.io/specification/2026-07-28 | yes | OPEN (specification text under the project's open license; confirm per page at fetch) | 8212a6ce5235177f3033da79a6d18dc712061b2a740f9a141bbee728813a87d1 |
| `MCP Tasks extension`, `io.modelcontextprotocol/tasks` | MCP Tasks extension | As published with revision 2026-07-28 | Model Context Protocol project | https://modelcontextprotocol.io/specification/2026-07-28 | yes | OPEN | 8212a6ce5235177f3033da79a6d18dc712061b2a740f9a141bbee728813a87d1 |
| `MCP Apps`, `io.modelcontextprotocol/ui`, `MCP Apps 2026-01-26` | MCP Apps extension | Specification 2026-01-26 (stable) | Model Context Protocol project | https://modelcontextprotocol.io/ (extensions section; exact URL to confirm) | yes | OPEN | d7bbd6fbf58aa7e7297f17adb680f7345f67d8897fb5360208cf1be8aeac4f76 |
| `A2A 1.0`, `Agent2Agent (A2A) protocol specification 1.0` | Agent2Agent (A2A) Protocol Specification | 1.0 (a v1.0.1 release also exists; the spec cites 1.0). Bindings: HTTP+JSON and JSON-RPC | Linux Foundation A2A project | https://a2a-protocol.org/ | yes | OPEN (Apache-2.0) | 012a5785243f274b7cf69b143c0e016eae323e33ced3013cae467b8a3603370f |
| `AG-UI 1.0`, `AG-UI protocol specification 1.0` | Agent-User Interaction (AG-UI) protocol specification | 1.0, which the site lists as the current version (checked 2026-12-24) | AG-UI protocol project | https://docs.ag-ui.com/spec/1.0 ; https://docs.ag-ui.com/spec/draft | yes | OPEN (MIT) | e39e76d89f1a79424699af95b1e6d32c83befd3da6aa8c3c3af0dc5917cf876e |
| `A2UI 1.0`, `A2UI specification 1.0`, `https://a2ui.org/a2a-extension/a2ui/v1.0` | Agent-to-UI (A2UI) specification and its A2A extension | 1.0 (the project repository calls it a release candidate, checked 2026-12-11), see open issues | A2UI project (Google) | https://a2ui.org/specification/v1.0-a2ui/ | yes | OPEN (Apache-2.0) | fc0de68b1bf06cdec4e3644240c6088e3ca928d14c3f33a459a839ecf68da2dc |
| `JSON Schema 2020-12` | JSON Schema: A Media Type for Describing JSON Documents (core and validation) | Draft 2020-12 | JSON Schema Org | https://json-schema.org/draft/2020-12 | yes | OPEN (BSD-3-Clause / AFL) | 79e2f0e576e37029dc4996ca9da6b24828a20ae45c37d0390c2747608a2f59ac |
| `JSON-RPC 2.0` | JSON-RPC 2.0 Specification | 2.0 (2013) | JSON-RPC Working Group | https://www.jsonrpc.org/specification | yes | FREE | 8fe1edfdca511d309e712e47447457ea5159b728ec02071a84593aed692aefeb |
| `OpenID Connect Core 1.0` | OpenID Connect Core 1.0 incorporating errata set 2 | 1.0 (errata set 2, 2023) | OpenID Foundation | https://openid.net/specs/openid-connect-core-1_0.html | yes | OPEN (OpenID IPR policy; copy allowed with notice) | 4d016752a645e8a3c259baa4173b5a90cb6c82898ce868fc8444adde262a5aed |
| `OpenTelemetry Specification`, `OpenTelemetry semantic conventions`, `OpenTelemetry generative-AI semantic conventions` | OpenTelemetry Specification (trace and metrics API), semantic conventions, and generative-AI conventions | Latest release (not pinned) | CNCF OpenTelemetry | https://opentelemetry.io/docs/specs/ ; https://opentelemetry.io/docs/specs/semconv/gen-ai/ | no | OPEN (Apache-2.0 / CC BY 4.0) | — |
| `C2PA Technical Specification`, `C2PA 2.2` | C2PA Technical Specification | 2.2 or later | Coalition for Content Provenance and Authenticity | https://c2pa.org/specifications/specifications/2.2/index.html | yes | OPEN (Community Specification License / CC BY-ND, confirm) | 4417256dddb18b5b946cbcabff949c4905cc58f67eca498b1bfd8972ce416aca |
| `IPTC Photo Metadata Standard`, `IPTC Digital Source Type` | IPTC Photo Metadata Standard; Digital Source Type NewsCodes vocabulary | Current vocabulary | IPTC | https://cv.iptc.org/newscodes/digitalsourcetype/ | yes | OPEN (CC BY 4.0) | 82a05a92c515c4dd1e47900d4b3824673eb848d09edb6fd7747e38744502a844 |
| `ECMA-424`, `CycloneDX 1.6` | CycloneDX Bill of Materials Specification (ECMA-424) | 1st edition, June 2024 (CycloneDX 1.6) | Ecma International; OWASP CycloneDX | https://ecma-international.org/publications-and-standards/standards/ecma-424/ | yes | ECMA | cc5644f25e9dc67611531c2566623ea77ece9dc072d66062d2f874b019866e6e |
| `SPDX 3.0`, `SPDX 3.0 specification` | System Package Data Exchange (SPDX) Specification | 3.0 (2024); 3.0.1 is the current patch release | Linux Foundation SPDX | https://spdx.github.io/spdx-spec/v3.0.1/ | yes | OPEN (CC BY 3.0) | a905ca11b54700955ba92b4dbdf9d35553852b82bfddf2fabc06cabc194e120a |
| `SPDX License List` | SPDX License List | Current version | Linux Foundation SPDX | https://spdx.org/licenses/ | yes | OPEN (CC0-1.0) | — |
| `SLSA specification v1.0`, `SLSA` | Supply-chain Levels for Software Artifacts (Build track) | v1.0 or later | OpenSSF | https://slsa.dev/spec/v1.0/ | yes | OPEN (Community Specification License 1.0) | 8908b5ce4bbfd28d92d1b10361f077b0693d6ae5bb6db403e25f9488526b8ea9 |
| `in-toto attestation framework` | in-toto Attestation Framework | Current release | in-toto project (CNCF) | https://github.com/in-toto/attestation | yes | OPEN (Apache-2.0) | d0268a16dede6936684ce5a8b66744ca8a0b67448d926dc06c96082623cfc99c |
| `OpenSSF Scorecard` | OpenSSF Scorecard checks | Current release | OpenSSF | https://scorecard.dev/ | no | OPEN (Apache-2.0) | — |
| `SARIF 2.1.0` | Static Analysis Results Interchange Format (SARIF) Version 2.1.0 | OASIS Standard, 2020-03-27 | OASIS | https://docs.oasis-open.org/sarif/sarif/v2.1.0/sarif-v2.1.0.html | yes | OASIS | 4c3f6a947c0322971f62a464c2db896850ca391313c58db8716c9c12e7073f48 |
| `XLIFF 2.1` | XLIFF Version 2.1 | OASIS Standard, 2018-02-13 (XLIFF 2.2 when approved) | OASIS | https://docs.oasis-open.org/xliff/xliff-core/v2.1/xliff-core-v2.1.html | yes | OASIS | c6a1f7ddf0849abfc624fda9ef7e3ef36564bf067516f05673ecdbcc7366d451 |

## 9. Accessibility and legislation

Chapters 04, 07-13, 17, 30, 35, 38-40.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `WCAG 2.2`, `W3C WCAG 2.2`, `Web Content Accessibility Guidelines (WCAG) 2.2` | Web Content Accessibility Guidelines (WCAG) 2.2 | W3C Recommendation, 2023-10-05 (WCAG 3.0 is a draft and not normative, ADR-0008 decision 4) | W3C | https://www.w3.org/TR/WCAG22/ | yes | W3C | 6e3c5fe397257cae509a2fb4752b73062cf8cbeb92c2cec618989b17e4cf7057 |
| `EN 301 549` | Accessibility requirements for ICT products and services | V3.2.1 (2021-03) at the time of the spec, latest harmonised edition (clauses 9, 10, 11) | ETSI | https://www.etsi.org/deliver/etsi_en/301500_301599/301549/ | no | FREE | — |
| `Directive (EU) 2019/882` | European Accessibility Act | Applies since 2025-06-28 | European Union | https://eur-lex.europa.eu/eli/dir/2019/882/oj | yes | LAW | — (download was empty; retry) |
| `Regulation (EU) 2024/1689` | Artificial Intelligence Act, Article 50 (transparency obligations) | Article 50 applies from 2026-08-02 | European Union | https://eur-lex.europa.eu/eli/reg/2024/1689/oj | yes | LAW | — (download was empty; retry) |

## 10. General and platform references

Chapters 00, 02, 04, 16, 19, 26, 34, 35, 37.

| Key(s) | Title | Edition / revision | Publisher | URL | Fetch | License | SHA-256 |
|---|---|---|---|---|---|---|---|
| `IEEE 754-2019` | IEEE Standard for Floating-Point Arithmetic | 2019 | IEEE | https://standards.ieee.org/ieee/754/6210/ | no | PAID | — |
| `IEEE Std 1003.1-2017` | POSIX.1-2017, §12.2 Utility Syntax Guidelines | 2017 | IEEE; The Open Group | https://pubs.opengroup.org/onlinepubs/9699919799/ | no | FREE | — |
| `ISO 8601` | Date and time - Representations for information interchange | Latest edition (not pinned; ISO 8601-1:2019 expected) | ISO | https://www.iso.org/iso-8601-date-and-time-format.html | no | ISO | — |
| `ISO 80000-2:2019` | Quantities and units - Part 2: Mathematics (informative) | 2019 | ISO/IEC | https://www.iso.org/search.html?q=ISO%2080000-2 | no | ISO | — |
| `ISO/IEC 25010:2023` | Systems and software engineering - Product quality model | 2023 | ISO/IEC | https://www.iso.org/search.html?q=ISO%2FIEC%2025010 | no | ISO | — |
| `Semantic Versioning 2.0.0`, `SemVer 2.0.0` | Semantic Versioning | 2.0.0 | semver.org | https://semver.org/spec/v2.0.0.html | yes | OPEN (CC BY 3.0) | f9d4b8b1a5e9a0de6621dbbc70d69fdf05310b7a737509317b94a7bddfb9409e |
| `SOURCE_DATE_EPOCH` | Reproducible Builds `SOURCE_DATE_EPOCH` specification | Current | Reproducible Builds | https://reproducible-builds.org/specs/source-date-epoch/ | yes | OPEN (CC BY-SA 4.0) | 50c108d57b873a1bd76c1223827d1838803e3bdc05466c0fb9fc1b2328933009 |
| `The Rust Reference`, `Rust Edition Guide`, `The Cargo Book` | Rust Reference; Rust Edition Guide (2024 edition); The Cargo Book | Latest stable toolchain | Rust Project | https://doc.rust-lang.org/ | no | OPEN (MIT or Apache-2.0) | — |
| `Platform C ABIs`, `Android NDK ABIs` | System V AMD64, AAPCS64, Microsoft x64 and x86, AAPCS32, WebAssembly C ABI; Android NDK ABIs (arm64-v8a, armeabi-v7a, x86_64, x86; 16 KB page alignment) | Current | Various | https://developer.android.com/ndk/guides/abis | no | FREE | — |
| `.NET interop documentation` | `LibraryImportAttribute`, `NativeLibrary`, `DllImportResolver`, function pointers | .NET 10 | Microsoft | https://learn.microsoft.com/en-us/dotnet/standard/native-interop/ | no | OPEN (CC BY 4.0, MIT) | — |
| `Adobe SWF File Format Specification` | SWF File Format Specification, version 19 (cited only to identify the excluded format, chapter 37) | Version 19 | Adobe | https://open-flash.github.io/mirrors/swf-spec-19.pdf (mirror) | no | FREE | — |

## 11. Informative literature (not standards)

These are cited in chapters 03, 04, 12, 14, 17, 19, 25, 36 as algorithm sources. They are listed so that the citation set is complete. They have no edition cell beyond the year, no URL and no hash.

| Reference | Used in |
|---|---|
| Porter and Duff, "Compositing Digital Images" (1984) | 03, 25 |
| Floyd and Steinberg (1976); Bayer (1973); Otsu (1979); Wu, "Efficient Statistical Computations for Optimal Color Quantization", Graphics Gems II (1991) | 14, 25 |
| Keys (1981); Mitchell and Netravali (1988) | 14 |
| Felzenszwalb and Huttenlocher, "Distance Transforms of Sampled Functions" (2012) | 25 |
| Knuth and Plass, "Breaking Paragraphs into Lines" (1981); Knuth, *The TeXbook*, Appendix G | 12, 19 |
| Bruls, Huizing and van Wijk, "Squarified Treemaps" (2000); Hyndman and Fan (1996); Scott (1979); Heckbert, "Nice Numbers for Graph Labels" (1990) | 17 |
| Sharma, Wu and Dalal, "The CIEDE2000 Color-Difference Formula" (2005); Machado, Oliveira and Fernandes (2009) | 17, 24, 25 |
| Wang, Bovik, Sheikh and Simoncelli, "Image quality assessment: from error visibility to structural similarity" (2004) | 36 |
| Schneier, "Description of a New Variable-Length Key, 64-Bit Block Cipher (Blowfish)" (1994) | 23 |
| The LaTeX Project: LaTeX2e, `amsmath`, `amssymb` documentation | 19 |

## Scan record (T00.04.01)

A grep scan of `docs/spec/*.md` (chapters 00-41 and README) and `docs/spec/adr/*.md` on 2026-12-11, plus a read of every chapter's "2. Normative references" section, produced these citation families. Every one appears in a table above.

| Family | Distinct citations found | Notes |
|---|---|---|
| `ECMA-NNN` | `ECMA-376` (201 uses, spellings `-1:2016`, `-1:2006`, `-1`, `-2:2021`, `-2:2016`, `-2:2006`, `-2`, `-3:2015`, `-3:2016`, `-3`, `-4:2016`, `-4`), `ECMA-388` (18), `ECMA-424` (2) | Chapters 14, 18 (`-2:2016`) and 20 (`-3:2016`) disagree with the others |
| `ISO NNNN`, `ISO/IEC NNNN` | 32000-1 / -2 (and bare `ISO 32000`), 19005-1 / -2 / -3 / -4, 14289-1 / -2, 29500 (-1, -2, -3, -4, bare), 15948, 10918-1 / -5, 14496-12 / -22, 12113, 18181-1, 15444-1, 14492, 23008-12, 19566-5, 26300, 25010, 16684-1, 15924, 8601, 80000-2, `ISO/CIE 11664-4` and `-6` | |
| `[MS-XXX]` | OI29500, PPTX, ODRAWXML, ODRAW, PPT, OFFCRYPTO, CFB, OVBA, XLSX, OLEDS, OE376, LCID, EMFPLUS, OSHARED, OFORMS, OLEPS, OFFMACRO, EMF, WMF, XAML (20 distinct) | |
| `RFC NNNN` | 49 distinct RFC numbers plus `RFC3161` | RFC 9053 appears only inside "RFC 9052/9053" |
| Unicode | UAX #9, #11, #14, #15, #24, #29, #44, #50; UTS #51; UTR #25, #53; UTN #28; CLDR; UCD | |
| W3C and WHATWG | SVG 1.1 / 2, Compositing and Blending 1, Filter Effects 1, CSS Masking 1, CSS Color 4, CSS Fonts 4, CSS Counter Styles 3, CSS 2.1, Selectors 3, CSS Syntax 3, Values 4, Text 3, Text Decoration 3, Lists 3, Writing Modes 4, Media Queries 5, Transforms, Animations, Web Animations 1, CSP 3, MathML Core / 3 / 4, XML Entity Definitions, XML 1.0, Namespaces, XSD 1.1, W3CDTF, SMIL 3.0, SMIL Animation, XLink, XSL, WOFF 1.0 / 2.0, EOT, MTX, PNG 3rd ed., InkML, WebVTT, WCAG 2.2, WAI-ARIA 1.2, ARIA Graphics, SVG-AAM, APG, XML-DSig 1.1, C14N, Exclusive C14N, XML Encryption, JLREQ, CLREQ, KLREQ, WHATWG HTML / Encoding / URL / Fetch | |
| OASIS | ODF 1.0 / 1.1 / 1.2 / 1.3 / 1.4, SARIF 2.1.0, XLIFF 2.1 | |
| Protocols | MCP 2026-07-28 (Tasks, Apps 2026-01-26), A2A 1.0, AG-UI 1.0, A2UI 1.0, JSON Schema 2020-12, JSON-RPC 2.0, OAuth 2.1, OpenID Connect Core 1.0, OpenTelemetry | |
| Other bodies | ETSI EN 319 122-1 / 132-1 / 142-1, EN 301 549, ITU-T T.4 / T.6 / T.81 / T.88 / T.800 / T.871 / H.265, ITU-R BT.601 / 709 / 2100 / 2390, IEC 61966-2-1, ICC.1, CIE 15, CIPA DC-008, FIPS 180-4 / 186-5 / 197, IEEE 754 / 1180 / 1003.1, SMPTE ST 2086, CTA-861.3, C2PA, IPTC, SPDX, CycloneDX, SLSA, in-toto, OpenSSF Scorecard, PKWARE APPNOTE, Adobe technical notes, EU legislation | |

## Open issues for the spec owner

The spec was not edited. These citations are ambiguous or inconsistent. Each should be resolved in the chapter in a later change, and the matching index row updated.

1. `ECMA-376-2:2016` (chapters 14 and 18) versus `ECMA-376-2:2021` everywhere else. Part 2 (OPC) 5th edition is 2021. Both spellings are accepted as keys until the chapters are aligned.
2. `ECMA-376-3:2016` (chapter 20) versus `ECMA-376-3:2015` (chapters 06, 21, 36). Both are accepted as keys. The 5th-edition year for Part 3 needs checking against the Ecma site.
3. Bare `ISO 32000` (two uses) and bare `ISO/IEC 29500-4` (chapter 21) name no edition or part. Treated as aliases of `ISO 32000-1:2008` and `ISO/IEC 29500-4:2016`.
4. Chapter 29 calls SVG 2 "normative for the `Svg2` profile", but SVG 2 is still a Candidate Recommendation and ADR-0008 decision 4 says drafts are not normative. The index records SVG 2 as informative input only.
5. A2UI 1.0: its repository called 1.0 a release candidate when checked (2026-12-11). Chapter 41 and ADR-0008 treat it as 1.0. Confirm the final status before M-level work on it. AG-UI 1.0 is settled: its site lists 1.0 as the current version (checked 2026-12-24). The schemas in the tests are those of the repository google/A2UI at commit 007636305526e1ede23008d0cca176aea0e33e6e (2026-12-18); the basic catalog is published on a2ui.org only (tests/PowerSharp.Agents.Tests/Surfaces/Fixtures/a2ui-1.0/REVISION.md).
6. Task T00.04.01 says "Unicode 16"; the spec, ADR-0008 and the baseline say Unicode 17.0 or later. The index uses 17.0.
7. Revision pins are inconsistent across chapters: [MS-OI29500], [MS-PPTX], [MS-ODRAWXML], [MS-OE376] and [MS-OSHARED] are pinned to a revision in chapters 07, 08 and 21, while every other chapter says "latest revision". The pinned revisions were not verified against Microsoft's revision history (only [MS-PPTX] 25.0 / 2024-08-20 was seen as a published revision). Verify when the fetch script first runs.
8. W3C PNG Third Edition "2025" comes from ADR-0008 and was not independently confirmed here. Several W3C modules are cited as "current publication" without a date; they need a date or version when the first copy is fetched.
9. No URL in this index was fetched or probed (downloading needs the owner's approval). URLs come from publisher landing pages known to the author or returned by web search. ISO entries use the ISO catalogue search where the catalogue page number was not confirmed; `iso.org/standard/NNNNN.html` links for PDF/A, PDF/UA-1, ISO/IEC 29500-1 and ISO/IEC 15948 are from memory. Verify all URLs when the fetch script first runs and at the first quarterly review.
10. [MS-OFFMACRO] was found at revision 1.5 (2016-09-14) with a separate [MS-OFFMACRO2] for "Version 2" of the format. The spec cites only [MS-OFFMACRO].
11. Chapters 17 and 20 say the revisions used are recorded here "(FR-CHR-191)" and "(FR-GEN-005)", and chapter 18 cites SR-SMA-009. Those requirements are satisfied by the "Edition / revision" column once the "latest" cells are replaced with exact revisions at first fetch.
