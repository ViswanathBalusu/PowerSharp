# XPS schemas

`XpsSchemaTests` validates exported packages against the XML schemas of the two XPS variants (spec 28 TR-XPS-002). The schemas are not
kept in the repository.

| Variant | Where the schemas come from |
|---|---|
| OpenXPS | The schema archive that Ecma publishes with ECMA-388, the suite `ecma-388-openxps-schemas` of `tests/external-suites.json`. Fetch it with `dotnet run tools/suites/FetchSuites.cs` |
| XPS 1.0 | The `.xsd` files of the XML Paper Specification 1.0 (FixedDocumentSequence, FixedDocument, FixedPage and DocumentStructure, with `xml.xsd`) in a directory that the variable `POWERSHARP_XPS_SCHEMAS` names |

Without the files the tests of the variant are inconclusive. The test of the validator itself needs no schema files.
