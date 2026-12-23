# Strict output in PowerPoint

Checks that PowerPoint opens the Strict files that PowerSharp writes without a repair (FR-PPTX-186; T21.07.05). It needs Windows with PowerPoint installed.

## What is automated

`StrictAcceptanceTests` in `tests/PowerSharp.Conformance` saves the decks that are built in the tests and every corpus file of the PPTX family that is neither hostile nor
malformed as Strict, each in its own format, with no other option. Every part must be valid against the Strict schemas of ISO/IEC 29500-1 and the extension schemas of [MS-PPTX]
and [MS-ODRAWXML], apart from errors that the input has already, and the file must load again as Strict without a repair that the input does not need.
`StrictSchemaTests` does the same with every part written from the model.

A valid file can still be refused: the graphic-data URI of an OLE object that the run of 2026-12-22 found is allowed by the schema. So the run below is needed too.

## Procedure

Follow [the acceptance run](powerpoint-acceptance.md); its files of the kind `strict` are the Strict outputs. Record the run below with the date, the PowerPoint version and build, the number
of Strict files and every exception.

## Runs

### 2026-12-22, PowerPoint 16.0 build 20625

The Strict outputs of the 63 decks of that [acceptance run](powerpoint-acceptance.md#runs) were opened by the script, without a repair except for the two decks that PowerPoint refuses as they
are.

### Open: a run after the changes of 2026-12-23

Since that run the corpus has grown, and Strict output writes more values in the Strict form: `m:val` of Office Math, `cs:defRPr` of chart styles, and the percentages of the extension
vocabularies (`a14`, `a3danim`, `psuz`), which are percent strings in the published schemas. No version of PowerPoint has opened those files yet.
