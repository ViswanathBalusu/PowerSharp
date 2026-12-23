# XPS schemas

`XpsSchemaTests` validates exported packages against the XML schemas of the two XPS variants (spec 28 TR-XPS-002). The schemas are not
kept in the repository. Set `POWERSHARP_XPS_SCHEMAS` to a directory with two folders:

| Folder | Content |
|---|---|
| `msxps` | The `.xsd` files of the XML Paper Specification 1.0 (FixedDocumentSequence, FixedDocument, FixedPage and DocumentStructure, with `xml.xsd`) |
| `openxps` | The `.xsd` files of ECMA-388, from the schema archive published with the standard |

Without the variable the corpus tests are inconclusive. The test of the validator itself needs no schema files.
