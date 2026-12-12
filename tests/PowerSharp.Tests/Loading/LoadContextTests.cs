// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of <see cref="LoadContext"/> (T07.15.03, spec 07 FR-DOM-302 and FR-DOM-303): the flags that format readers read, the count of
/// dropped embedded binaries and the single PS0716 summary.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LoadContextTests
{
    private static LoadContext NewContext(LoadOptions options, out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (options.Diagnostics with { Sink = sink }).CreateReporter();
        return new LoadContext(options, reporter);
    }

    // ---- The flags (FR-DOM-302, FR-DOM-303) ----

    [TestMethod]
    [Requirement("FR-DOM-302")]
    [Requirement("FR-DOM-303")]
    public void Flags_OfTheDefaultOptions_AreOffAndUndeclared()
    {
        LoadContext context = NewContext(new LoadOptions(), out _);

        Assert.IsFalse(context.DropEmbeddedBinaries);
        Assert.IsNull(context.DefaultTextLanguage);
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    [Requirement("FR-DOM-303")]
    public void Flags_OfTheOptions_AreExposedToTheReaders()
    {
        var options = new LoadOptions { DropEmbeddedBinaries = true, DefaultTextLanguage = "de-DE" };

        LoadContext context = NewContext(options, out _);

        Assert.IsTrue(context.DropEmbeddedBinaries);
        Assert.AreEqual("de-DE", context.DefaultTextLanguage);
        Assert.AreSame(options, context.Options);
    }

    [TestMethod]
    [Requirement("FR-DOM-303")]
    public void EffectiveLanguage_DeclaredLanguageWins_ElseTheDefault()
    {
        LoadContext context = NewContext(new LoadOptions { DefaultTextLanguage = "fr-CA" }, out _);

        Assert.AreEqual("en-GB", context.EffectiveLanguage("en-GB"));
        Assert.AreEqual("fr-CA", context.EffectiveLanguage(null));
        Assert.AreEqual("fr-CA", context.EffectiveLanguage(string.Empty));
    }

    [TestMethod]
    [Requirement("FR-DOM-303")]
    public void EffectiveLanguage_WithoutADefault_StaysUndeclared()
    {
        LoadContext context = NewContext(new LoadOptions(), out _);

        Assert.IsNull(context.EffectiveLanguage(null));
        Assert.IsNull(context.EffectiveLanguage(string.Empty));
        Assert.AreEqual("ja", context.EffectiveLanguage("ja"));
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        DiagnosticsReporter reporter = DiagnosticsOptions.Default.CreateReporter();

        Assert.Throws<ArgumentNullException>(() => new LoadContext(null!, reporter));
        Assert.Throws<ArgumentNullException>(() => new LoadContext(new LoadOptions(), null!));
    }

    [TestMethod]
    public void Diagnostics_IsTheReporterOfTheLoad()
    {
        DiagnosticsReporter reporter = DiagnosticsOptions.Default.CreateReporter();

        var context = new LoadContext(new LoadOptions(), reporter);

        Assert.AreSame(reporter, context.Diagnostics);
    }

    // ---- Dropping (FR-DOM-302) ----

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void TryDrop_WithTheOptionOff_KeepsThePayloadAndCountsNothing()
    {
        LoadContext context = NewContext(new LoadOptions(), out CollectingDiagnosticsSink sink);

        Assert.IsFalse(context.TryDrop(EmbeddedBinaryKind.OleObject));
        Assert.IsFalse(context.TryDrop(EmbeddedBinaryKind.ActiveXControl, 4));
        Assert.IsFalse(context.TryDrop(EmbeddedBinaryKind.VbaProject));
        context.ReportDroppedBinaries();

        Assert.AreEqual(0, context.DroppedCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void TryDrop_WithTheOptionOn_DropsAndCountsEachKind()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out _);

        Assert.IsTrue(context.TryDrop(EmbeddedBinaryKind.OleObject));
        Assert.IsTrue(context.TryDrop(EmbeddedBinaryKind.OleObject));
        Assert.IsTrue(context.TryDrop(EmbeddedBinaryKind.ActiveXControl, 3));
        Assert.IsTrue(context.TryDrop(EmbeddedBinaryKind.VbaProject));

        Assert.AreEqual(2, context.GetDroppedCount(EmbeddedBinaryKind.OleObject));
        Assert.AreEqual(3, context.GetDroppedCount(EmbeddedBinaryKind.ActiveXControl));
        Assert.AreEqual(1, context.GetDroppedCount(EmbeddedBinaryKind.VbaProject));
        Assert.AreEqual(6, context.DroppedCount);
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void ReportDroppedBinaries_AfterManyDrops_ReportsOneInfoDiagnosticWithTheCounts()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out CollectingDiagnosticsSink sink);
        _ = context.TryDrop(EmbeddedBinaryKind.OleObject, 2);
        _ = context.TryDrop(EmbeddedBinaryKind.ActiveXControl);
        _ = context.TryDrop(EmbeddedBinaryKind.VbaProject);
        _ = context.TryDrop(EmbeddedBinaryKind.OleObject);

        context.ReportDroppedBinaries();

        Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS0716", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual(DiagnosticCategory.Security, diagnostic.Category);
        Assert.AreEqual("DropEmbeddedBinaries removed OLE, ActiveX or VBA data (3 OLE objects, 1 ActiveX control, 1 VBA project).", diagnostic.Message);
        string[] expectedArguments = ["oleObjects=3", "activeXControls=1", "vbaProjects=1"];
        CollectionAssert.AreEqual(expectedArguments, diagnostic.Arguments.Select(static pair => pair.Key + "=" + pair.Value).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void ReportDroppedBinaries_OnlyOneKind_NamesOnlyThatKind()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out CollectingDiagnosticsSink sink);
        _ = context.TryDrop(EmbeddedBinaryKind.VbaProject);

        context.ReportDroppedBinaries();

        Assert.AreEqual("DropEmbeddedBinaries removed OLE, ActiveX or VBA data (1 VBA project).", Assert.ContainsSingle(sink.Diagnostics).Message);
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void ReportDroppedBinaries_CalledTwice_ReportsOnce()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out CollectingDiagnosticsSink sink);
        _ = context.TryDrop(EmbeddedBinaryKind.OleObject);

        context.ReportDroppedBinaries();
        context.ReportDroppedBinaries();

        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void ReportDroppedBinaries_WithNothingDropped_ReportsNothing()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out CollectingDiagnosticsSink sink);

        context.ReportDroppedBinaries();

        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void TryDrop_AfterTheSummary_StillDropsAndCountsButDoesNotReportAgain()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out CollectingDiagnosticsSink sink);
        _ = context.TryDrop(EmbeddedBinaryKind.OleObject);
        context.ReportDroppedBinaries();

        Assert.IsTrue(context.TryDrop(EmbeddedBinaryKind.OleObject));
        context.ReportDroppedBinaries();

        Assert.AreEqual(2, context.GetDroppedCount(EmbeddedBinaryKind.OleObject));
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void ReportDroppedBinaries_SuppressedCode_IsNotDeliveredButTheCountsStay()
    {
        var options = new LoadOptions
        {
            DropEmbeddedBinaries = true,
            Diagnostics = DiagnosticsOptions.Default with { Suppressed = new HashSet<DiagnosticCode> { DiagnosticCode.Parse("PS0716", CultureInfo.InvariantCulture) } },
        };
        LoadContext context = NewContext(options, out CollectingDiagnosticsSink sink);
        _ = context.TryDrop(EmbeddedBinaryKind.ActiveXControl, 2);

        context.ReportDroppedBinaries();

        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(2, context.GetDroppedCount(EmbeddedBinaryKind.ActiveXControl));
    }

    [TestMethod]
    [Requirement("FR-DOM-302")]
    public void TryDrop_FromParallelWorkers_CountsEveryDrop()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out CollectingDiagnosticsSink sink);

        Parallel.For(0, 2000, index => context.TryDrop((EmbeddedBinaryKind)(index % 3)));
        context.ReportDroppedBinaries();

        Assert.AreEqual(667, context.GetDroppedCount(EmbeddedBinaryKind.OleObject));
        Assert.AreEqual(667, context.GetDroppedCount(EmbeddedBinaryKind.ActiveXControl));
        Assert.AreEqual(666, context.GetDroppedCount(EmbeddedBinaryKind.VbaProject));
        Assert.AreEqual("DropEmbeddedBinaries removed OLE, ActiveX or VBA data (667 OLE objects, 667 ActiveX controls, 666 VBA projects).", Assert.ContainsSingle(sink.Diagnostics).Message);
    }

    [TestMethod]
    public void TryDrop_InvalidArguments_Throw()
    {
        LoadContext context = NewContext(new LoadOptions { DropEmbeddedBinaries = true }, out _);

        Assert.Throws<ArgumentOutOfRangeException>(() => context.TryDrop((EmbeddedBinaryKind)3));
        Assert.Throws<ArgumentOutOfRangeException>(() => context.TryDrop(EmbeddedBinaryKind.OleObject, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => context.GetDroppedCount((EmbeddedBinaryKind)(-1)));
    }
}
