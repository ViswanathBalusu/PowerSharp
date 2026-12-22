# PPTX normalizations of the round-trip diff

TR-PPTX-002 asks for zero semantic differences on a PPTX round trip outside documented normalizations. These are the rules of the semantic diff of
[chapter 36](../spec/36-testing-quality-corpus.md) section 6.2 that a PPTX round trip may rely on. They are configured in
`tests/PowerSharp.Conformance/Pptx/PptxNormalizations.cs` and tested on paired snippets in `PptxNormalizationTests.cs`. The rules of PPTX itself (`NR-21-nn`) are in
`tests/PowerSharp.Conformance/Normalizations/pptx.json`; each accepts only what a requirement makes writers add.

| Rule | Accepts | Why it holds for PPTX |
|---|---|---|
| NR-21-01 | An empty `a:effectLst` added to `p:bgPr` | SR-FMT-041 makes writers emit it |
| NR-21-02 | An empty `a:lstStyle` added to a text body | SR-TXT-120 makes writers emit it |
| NR-21-03 | Added presentation-properties, view-properties and table-styles parts | FR-PPTX-076 makes writers add them with defaults |
| NR-21-04 | Empty `a:objectDefaults` and `a:extraClrSchemeLst` added to a theme | SR-THM-001 makes writers emit them |
| NR-36-01 | Namespace prefixes and placement of declarations | Names are namespace URI and local name (TR-PPTX-002); PowerSharp declares prefixes in the order of chapter 21 section 6.8 |
| NR-36-02 | Attribute order | It has no meaning (TR-PPTX-002) |
| NR-36-03 | An attribute with its schema default on one side only | For listed attributes the default and absence are the same (TR-PPTX-002); attributes that inherit when absent are never listed |
| NR-36-04 | Other lexical forms of a typed value | Booleans as 1 or true, Strict percentages with a percent sign |
| NR-36-05 | Other relationship IDs for the same target | An ID only names a relationship of its part (TR-PPTX-002) |
| NR-36-06 | Child order of the document properties | `docProps/app.xml` and `docProps/core.xml` are `xsd:all` content models |
| NR-36-07 | Order of `mc:Ignorable` and `Requires` prefixes | They are sets of namespaces |
| NR-36-08 | Whitespace between elements of element-only content | Indentation (TR-PPTX-002); the text of `a:t` is kept |
| NR-36-09 | XML declaration, comments, processing instructions | No part of the presentation |
| NR-36-10 | ZIP entry order, compression, timestamps | A rewritten package follows chapter 21 section 6.7 |
| NR-36-11 | Default or Override content-type entries | A part has one content type either way |
| NR-36-12 | Relationship order | PowerSharp writes ascending IDs (SR-PPTX-003) |
| NR-36-13 | Values rounded to model precision | The model keeps percentages in thousandths of a percent (chapter 04) |

## Measured on the corpus (2026-12-22)

A save without edits of the loadable `format:pptx and not hostile and not malformed` files copies every part verbatim; only NR-36-10 applies. With
`ForceRewrite`, decks written by PowerPoint need NR-36-01, 06, 10 and 12, and the LibreOffice deck also 02, 03, 08 and 11.

Every file of the corpus passes `CorpusRoundTripTests`, verbatim and with `ForceRewrite`. The LibreOffice deck needs NR-21-01 to NR-21-04 with `ForceRewrite`.
