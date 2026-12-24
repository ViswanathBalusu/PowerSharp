# Checking OpenDocument output

Three checks look at the OpenDocument files that PowerSharp writes ([spec 23](../spec/23-odp-io.md), TR-ODP-003, TR-ODP-007, TR-ODP-009).

## RELAX NG schemas

The schemas of ODF 1.2, 1.3 and 1.4 (OASIS Standards) are external suites: `odf-1.2-schemas`, `odf-1.3-schemas` and `odf-1.4-schemas` in
[tests/external-suites.json](../../tests/external-suites.json). They are never in git. Fetch them once:

```bash
dotnet run tools/suites/FetchSuites.cs
```

Without them the schema tests are inconclusive, and the other tests skip the check. The nightly workflow fetches them.

`PowerSharp.Testing.Conformance.RelaxNgSchema` is the validator. .NET has none, and no other program is needed.
`PowerSharp.Testing.Odf.OdfSchemaValidation` applies it to a file:

- a package: `content.xml`, `styles.xml`, `meta.xml` and `settings.xml` of the document and of each embedded object, the manifest, and the signature files;
- a flat document: the whole file;
- the schema is that of the edition in the version attribute of each part; encrypted parts are left out.

ODF allows foreign elements and attributes in an *extended* document. They are removed before the check, as ODF 1.3 Part 3, sections 2.2.2 and 3.17 say: a foreign element in a
paragraph loses its tags, any other foreign element is removed with its content. A document written with `OdfExtensions.None` has to be valid as it is (`isStrict`).

| Test | What it checks |
|---|---|
| `OdfSchemaValidationTests` (PowerSharp.Conformance) | Every PPTX of the corpus in each edition, strict and extended, as a package and flat; broken documents that must fail |
| `AssertValidWhenCached` in the ODF tests of PowerSharp.Tests | The files that those tests write |
| `RelaxNgSchemaTests` (PowerSharp.TestUtilities.Tests) | The validator |

Run the conformance suite alone:

```bash
dotnet test tests/PowerSharp.Conformance -c Release -- --filter "FullyQualifiedName~OdfSchemaValidationTests"
```

## LibreOffice

The tests write their files to a folder when `POWERSHARP_ODP_OUTPUT` names one. LibreOffice then opens them without repair, and the script ends with an error when one does not open:

```bash
export POWERSHARP_ODP_OUTPUT="$PWD/artifacts/odp"
dotnet test tests/PowerSharp.Conformance -c Release -- --filter "FullyQualifiedName~OdfSchemaValidationTests"
eng/interop/odp-open-in-libreoffice.sh "$POWERSHARP_ODP_OUTPUT/corpus"
```

`eng/interop/libreoffice-odf.py` has more commands: `signatures` lists the document signatures as LibreOffice judges them, and `save` stores a file again, with a password and as an older
edition when asked. Neither the library nor a test starts LibreOffice.

## Lossless round trip

`LosslessOdpRoundTripTests` sends the PPTX corpus to ODP and back with the markers of PowerSharp. A difference needs a loss in the conversion report for the same element. The reports are
in `reports/odp-lossless` next to the test program, one folder for each file.

## Comparison with another validator

`xmllint --relaxng` of macOS agrees with the validator on 860 of 870 parts of the strict ODF 1.3 decks. The other ten are `styles.xml` parts in which cell styles and
`table:table-template` elements alternate: `xmllint` rejects them, and accepts the same elements when the templates come last. An interleave has no order, so both must be valid.
A schema with one interleave inside another shows the fault of `xmllint` without ODF: it accepts `a a c c` and rejects `a c a c`.
