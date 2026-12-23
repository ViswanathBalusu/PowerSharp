// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Tests.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet;

/// <summary>A workbook without a chart, and the exceptions and options of the workbook API (T16.03.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StandaloneWorkbookTests
{
    private sealed class Source(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }

    // The same reader that opens the workbook of a chart, which the workbook view of chapter 31 uses (FR-CHM-270).
    [TestMethod]
    [Requirement("IR-CHM-003")]
    [Requirement("FR-CHM-270")]
    public void APackageStream_OpensWithoutAChart()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        WorkbookReadResult result = WorkbookPackageReader.Read(new Source(WorkbookTestPackages.Package()), ChartWorkbookOptions.Default, scope);

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        ChartWorkbook workbook = result.Workbook!;
        Assert.AreEqual("Sheet1", workbook.Worksheets.Single().Name);
        workbook.GetCell("Sheet1!B2").SetValue(42d);
        Assert.AreEqual(42d, workbook.GetCell("Sheet1!B2").Value.Number);
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    [Requirement("FR-CHM-323")]
    public void EveryException_IsAPowerSharpExceptionWithTheCell()
    {
        ChartWorkbookException[] thrown =
        [
            new FormulaSyntaxException(1, "x", "Sheet1!A1"),
            new InvalidCellReferenceException("??", "x", "Sheet1!A1"),
            new UnsupportedCellValueException(typeof(object), "x", "Sheet1!A1"),
            new FormulaCircularReferenceException(["Sheet1!A1"]),
        ];

        foreach (ChartWorkbookException exception in thrown)
        {
            Assert.IsInstanceOfType<PowerSharpException>(exception);
            Assert.AreEqual("Sheet1!A1", exception.CellReference, exception.GetType().Name);
        }

        Assert.AreEqual(
            thrown.Length,
            typeof(ChartWorkbookException).Assembly.GetTypes().Count(static type => type.IsSubclassOf(typeof(ChartWorkbookException))),
            "A new subclass needs a case here.");
    }

    [TestMethod]
    [Requirement("IR-CHM-005")]
    public void Options_AreValidatedWhenTheyAreMade()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartWorkbookOptions { MaxCells = 0 });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartWorkbookOptions { Calculation = (CalculationMode)99 });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new ChartWorkbookOptions { FormatCulture = null! });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ChartSaveOptions { ExtendedFallback = (ExtendedChartFallback)99 });
    }
}
