# XPS schemas

`XpsSchemaTests` validates exported packages against the XML schemas of the two XPS variants (spec 28 TR-XPS-002). The schemas are not
kept in the repository.

| Variant | Where the schemas come from |
|---|---|
| OpenXPS | The schema archive that Ecma publishes with ECMA-388, the suite `ecma-388-openxps-schemas` of `tests/external-suites.json`. Fetch it with `dotnet run tools/suites/FetchSuites.cs` |
| XPS 1.0 | The `.xsd` files of the XML Paper Specification 1.0 (FixedDocumentSequence, FixedDocument, FixedPage and DocumentStructure, with `xml.xsd`) in a directory that the variable `POWERSHARP_XPS_SCHEMAS` names. Without it, the schemas of ECMA-388 with the namespaces of XPS 1.0 |

Nobody publishes the schemas of XPS 1.0 any more. Both variants have the same model in different namespaces, so the changed schemas of ECMA-388 find a wrong
element, attribute or value of MS XPS markup too. They do not show where the two standards differ.

Without the files of ECMA-388 the tests are inconclusive. The test of the validator itself needs no schema files.
