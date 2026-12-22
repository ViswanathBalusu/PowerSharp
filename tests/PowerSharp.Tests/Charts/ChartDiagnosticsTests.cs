// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts;

/// <summary>
/// Tests of the diagnostic codes of the chart model (spec 16 section 8.1, FR-CHM-907, T16.04.01). The expected codes, names, severities and
/// messages are the rows of the table of section 8.1, not values read back from the registry.
/// </summary>
[TestClass]
public sealed class ChartDiagnosticsTests
{
    private const string PartName = "/ppt/charts/chart1.xml";
    private const string ElementPath = "/c:chartSpace/c:chart/c:plotArea/c:barChart/c:ser[2]";

    [TestMethod]
    [Requirement("FR-CHM-907")]
    [DataRow("PS1601", "ChartPartMissing", DiagnosticSeverity.Warning, "A chart frame's relationship target is missing or is not a chart part.")]
    [DataRow("PS1602", "InvalidChartValue", DiagnosticSeverity.Warning, "An attribute value is unparseable or out of range.")]
    [DataRow("PS1603", "DuplicateSeriesIndex", DiagnosticSeverity.Warning, "Two series share c:idx.")]
    [DataRow("PS1604", "DanglingAxisReference", DiagnosticSeverity.Warning, "A group or c:crossAx references a missing axis.")]
    [DataRow("PS1605", "CacheIndexOutOfRange", DiagnosticSeverity.Warning, "A point index is at or above ptCount, or duplicated.")]
    [DataRow("PS1606", "CacheValueNotNumeric", DiagnosticSeverity.Warning, "A number cache holds non-numeric text.")]
    [DataRow("PS1607", "WorkbookMissingOrCorrupt", DiagnosticSeverity.Warning, "The embedded workbook is missing or unreadable.")]
    [DataRow("PS1608", "WorkbookNotEditable", DiagnosticSeverity.Info, "The workbook is Xlsb, legacy BIFF or encrypted.")]
    [DataRow("PS1609", "ExternalWorkbookUnresolved", DiagnosticSeverity.Warning, "No resolver is configured or resolution failed.")]
    [DataRow("PS1612", "StaleCacheOnSave", DiagnosticSeverity.Info, "Stale caches were written because RefreshStaleCaches is false.")]
    [DataRow("PS1613", "Date1904Mismatch", DiagnosticSeverity.Warning, "Chart and workbook date systems differ at load.")]
    [DataRow("PS1615", "ExtendedFallbackRetained", DiagnosticSeverity.Info, "A chartEx was saved with its original fallback or a placeholder because no snapshot service was available.")]
    [DataRow("PS1616", "UnknownExtendedLayout", DiagnosticSeverity.Warning, "A cx:series@layoutId is not known.")]
    [DataRow("PS1617", "InvalidLabelPositionForKind", DiagnosticSeverity.Warning, "c:dLblPos is not allowed for the group kind.")]
    [DataRow("PS1618", "StyleOutOfRange", DiagnosticSeverity.Warning, "c:style or c14:style is outside its range.")]
    [DataRow("PS1624", "LegendEntryIndexOutOfRange", DiagnosticSeverity.Warning, "A c:legendEntry@idx lies beyond the entry enumeration.")]
    [DataRow("PS1625", "ChartLimitExceeded", DiagnosticSeverity.Warning, "The chart limit {limit} ({value}) was exceeded, so the chart is not read. Its part is kept.")]
    public void Codes_OfTheChartModel_AreRegisteredOnceWithTheNameSeverityAndMessageOfSection81(string code, string name, DiagnosticSeverity severity, string message)
    {
        var parsed = DiagnosticCode.Parse(code);

        Assert.AreEqual(1, CodeCatalog.All.Count(info => info.Code == parsed), code + " is registered once.");
        Assert.AreEqual(1, CodeCatalog.All.Count(info => info.Kind == DiagnosticCodeKind.Diagnostic && info.Name == name), name + " is a unique name.");
        Assert.IsTrue(CodeCatalog.TryGet(parsed, out CodeInfo? info));
        Assert.AreEqual(name, info.Name);
        Assert.AreEqual(DiagnosticCodeKind.Diagnostic, info.Kind);
        Assert.AreEqual(16, info.Chapter);
        Assert.AreEqual(severity, info.Severity);
        Assert.AreEqual(message, info.MessageTemplate);
        Assert.IsFalse(info.IsRetired);

        DiagnosticDescriptor descriptor = ChartDiagnostics.Descriptors.Single(d => d.Code == parsed);
        Assert.AreEqual(name, descriptor.Name);
        Assert.AreEqual(severity, descriptor.DefaultSeverity);
        Assert.AreEqual(message, descriptor.MessageTemplate.Template);
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void Descriptors_AreTheSeventeenCodesOfTheChartModelInNumberOrder()
    {
        string[] codes = [.. ChartDiagnostics.Descriptors.Select(static d => d.Code.Value)];

        string[] expected =
        [
            "PS1601", "PS1602", "PS1603", "PS1604", "PS1605", "PS1606", "PS1607", "PS1608", "PS1609",
            "PS1612", "PS1613", "PS1615", "PS1616", "PS1617", "PS1618", "PS1624", "PS1625",
        ];
        CollectionAssert.AreEqual(expected, codes);

        Assert.AreSame(ChartDiagnostics.ChartPartMissing, ChartDiagnostics.Descriptors[0]);
        Assert.AreSame(ChartDiagnostics.InvalidChartValue, ChartDiagnostics.Descriptors[1]);
        Assert.AreSame(ChartDiagnostics.DuplicateSeriesIndex, ChartDiagnostics.Descriptors[2]);
        Assert.AreSame(ChartDiagnostics.DanglingAxisReference, ChartDiagnostics.Descriptors[3]);
        Assert.AreSame(ChartDiagnostics.CacheIndexOutOfRange, ChartDiagnostics.Descriptors[4]);
        Assert.AreSame(ChartDiagnostics.CacheValueNotNumeric, ChartDiagnostics.Descriptors[5]);
        Assert.AreSame(ChartDiagnostics.WorkbookMissingOrCorrupt, ChartDiagnostics.Descriptors[6]);
        Assert.AreSame(ChartDiagnostics.WorkbookNotEditable, ChartDiagnostics.Descriptors[7]);
        Assert.AreSame(ChartDiagnostics.ExternalWorkbookUnresolved, ChartDiagnostics.Descriptors[8]);
        Assert.AreSame(ChartDiagnostics.StaleCacheOnSave, ChartDiagnostics.Descriptors[9]);
        Assert.AreSame(ChartDiagnostics.Date1904Mismatch, ChartDiagnostics.Descriptors[10]);
        Assert.AreSame(ChartDiagnostics.ExtendedFallbackRetained, ChartDiagnostics.Descriptors[11]);
        Assert.AreSame(ChartDiagnostics.UnknownExtendedLayout, ChartDiagnostics.Descriptors[12]);
        Assert.AreSame(ChartDiagnostics.InvalidLabelPositionForKind, ChartDiagnostics.Descriptors[13]);
        Assert.AreSame(ChartDiagnostics.StyleOutOfRange, ChartDiagnostics.Descriptors[14]);
        Assert.AreSame(ChartDiagnostics.LegendEntryIndexOutOfRange, ChartDiagnostics.Descriptors[15]);
        Assert.AreSame(ChartDiagnostics.ChartLimitExceeded, ChartDiagnostics.Descriptors[16]);
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void Descriptors_DoNotRepeatTheCodesOfTheWorkbookModel()
    {
        string[] chart = [.. ChartDiagnostics.Descriptors.Select(static d => d.Code.Value)];
        string[] workbook = [.. SpreadsheetDiagnostics.Descriptors.Select(static d => d.Code.Value)];

        Assert.AreEqual(0, chart.Intersect(workbook).Count());

        // Together they are the 23 codes of the table of section 8.1 (PS1619 and PS1621 are reserved, not registered).
        string[] all = [.. chart.Concat(workbook).Order()];
        Assert.AreEqual(23, all.Length);
        Assert.AreEqual(23, all.Distinct().Count());
        Assert.IsTrue(all.All(static code => CodeCatalog.TryGet(DiagnosticCode.Parse(code), out _)));
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void CreateLocation_SetsThePartNameAndTheElementPath()
    {
        DiagnosticLocation location = ChartDiagnostics.CreateLocation(PartName, ElementPath);

        Assert.AreEqual(PartName, location.PartName);
        Assert.AreEqual(ElementPath, location.XmlPath);
        Assert.IsNull(location.Line);
        Assert.IsNull(location.ByteOffset);
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void CreateLocation_WithAMissingPartOrPath_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ChartDiagnostics.CreateLocation(null!, ElementPath));
        Assert.ThrowsExactly<ArgumentNullException>(() => ChartDiagnostics.CreateLocation(PartName, null!));
        Assert.ThrowsExactly<ArgumentException>(() => ChartDiagnostics.CreateLocation(string.Empty, ElementPath));
        Assert.ThrowsExactly<ArgumentException>(() => ChartDiagnostics.CreateLocation(PartName, string.Empty));
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void Report_DeliversTheStableCodeThePartNameAndTheElementPath()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        ChartDiagnostics.Report(reporter, ChartDiagnostics.DuplicateSeriesIndex, PartName, ElementPath);

        Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS1603", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("Two series share c:idx.", diagnostic.Message);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
        Assert.AreEqual(ElementPath, diagnostic.Location?.XmlPath);
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void Report_EveryCode_CarriesItsOwnCodeAndSeverity()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        foreach (DiagnosticDescriptor descriptor in ChartDiagnostics.Descriptors)
        {
            ChartDiagnostics.Report(reporter, descriptor, PartName, ElementPath + "/" + descriptor.Code.Value);
        }

        Assert.HasCount(17, sink.Diagnostics);
        for (int i = 0; i < sink.Diagnostics.Count; i++)
        {
            Assert.AreEqual(ChartDiagnostics.Descriptors[i].Code, sink.Diagnostics[i].Code);
            Assert.AreEqual(ChartDiagnostics.Descriptors[i].DefaultSeverity, sink.Diagnostics[i].Severity);
            Assert.AreEqual(PartName, sink.Diagnostics[i].Location?.PartName);
            Assert.AreEqual(ElementPath + "/" + ChartDiagnostics.Descriptors[i].Code.Value, sink.Diagnostics[i].Location?.XmlPath);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void Report_TwoElementsOfOnePart_AreTwoDiagnostics()
    {
        // The registry messages have no placeholders; the element path keeps two elements of one part from collapsing into one diagnostic.
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        ChartDiagnostics.Report(reporter, ChartDiagnostics.InvalidChartValue, PartName, "/c:chartSpace/c:chart/c:autoTitleDeleted");
        ChartDiagnostics.Report(reporter, ChartDiagnostics.InvalidChartValue, PartName, "/c:chartSpace/c:roundedCorners");

        Assert.HasCount(2, sink.Diagnostics);
        Assert.AreEqual("/c:chartSpace/c:chart/c:autoTitleDeleted", sink.Diagnostics[0].Location?.XmlPath);
        Assert.AreEqual("/c:chartSpace/c:roundedCorners", sink.Diagnostics[1].Location?.XmlPath);
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void Report_WithAKey_CountsRaisesWithTheSameKeyOnce()
    {
        // PS1612 is reported once per chart: every stale reference of the chart passes the key of the chart.
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        ChartDiagnostics.Report(reporter, ChartDiagnostics.StaleCacheOnSave, PartName, "/c:chartSpace/c:chart/c:plotArea/c:barChart/c:ser[0]/c:val", deduplicationKey: PartName);
        ChartDiagnostics.Report(reporter, ChartDiagnostics.StaleCacheOnSave, PartName, "/c:chartSpace/c:chart/c:plotArea/c:barChart/c:ser[1]/c:val", deduplicationKey: PartName);

        Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS1612", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
    }

    [TestMethod]
    [Requirement("FR-CHM-907")]
    public void Report_WithNullArguments_Throws()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentNullException>(() => ChartDiagnostics.Report(null!, ChartDiagnostics.ChartPartMissing, PartName, ElementPath));
        Assert.ThrowsExactly<ArgumentNullException>(() => ChartDiagnostics.Report(reporter, null!, PartName, ElementPath));
        Assert.ThrowsExactly<ArgumentNullException>(() => ChartDiagnostics.Report(reporter, ChartDiagnostics.ChartPartMissing, null!, ElementPath));
        Assert.ThrowsExactly<ArgumentException>(() => ChartDiagnostics.Report(reporter, ChartDiagnostics.ChartPartMissing, PartName, string.Empty));
    }
}
