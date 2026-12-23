# Formula conformance

`manifest.json` holds the cells of one workbook and, for each formula, the value that Excel computed (spec 16 section 6.11, TR-CHM-011). `tests/PowerSharp.Conformance/Charts/Formulas/FormulaConformanceTests.cs` builds the workbook, recalculates it fully and compares every case; numbers agree to 15 significant digits, texts and errors exactly. The workbook itself is not kept: Office writes user metadata into it, and it cannot be rebuilt without Office.

The values were measured with Excel 16.0 build 20625 (32-bit, Office Home & Business 2019) by automation: each formula of the list was entered in a cell, the workbook was calculated fully and `Value2` (the error text for errors) was read. That version has no XLOOKUP, XMATCH, LET, SEQUENCE, FILTER, SORT or UNIQUE; their cases are marked `"source": "hand"` and follow the Microsoft function reference and spec 16 section 6.11.8. They are to be confirmed with an Excel that has dynamic arrays.

The suite lists the deviations from Excel that the specification documents in `s_documented`.
