// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the repair catalog and the load report of spec 21 sections 6.10 and 8.1 (<see cref="RepairCatalog"/>, <see cref="RepairLog"/>,
/// <see cref="LoadReportBuilder"/> and <see cref="LoadReport"/>, T21.01.08): that PS2101 to PS2122 are registered with the names and severities of the
/// table of section 8.1, that the catalog holds the rows of section 6.10 with their "Strict fails" flags, that a repair is reported once per (code, part),
/// that the strict policy refuses exactly the rows marked so, and that the report lists repairs, preserved counts, lazy parts and stage timings. The
/// expected codes, names, flags and counts are written out from the two tables and from the calls of each test, not read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-240")]
[Requirement("FR-PPTX-241")]
[Requirement("FR-PPTX-242")]
public sealed class RepairCatalogTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string ChartType = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";
    private const string SlideA = "/ppt/slides/slide1.xml";
    private const string SlideB = "/ppt/slides/slide2.xml";

    // Section 8.1 of the chapter: code, name, severity.
    private static readonly (string Code, string Name, DiagnosticSeverity Severity)[] s_table =
    [
        ("PS2101", "ContentTypeMissing", DiagnosticSeverity.Warning),
        ("PS2102", "ContentTypeMismatch", DiagnosticSeverity.Warning),
        ("PS2103", "PartUnreadable", DiagnosticSeverity.Warning),
        ("PS2104", "RelationshipTargetMissing", DiagnosticSeverity.Warning),
        ("PS2105", "PartNameConflict", DiagnosticSeverity.Warning),
        ("PS2106", "RelationshipIdDuplicate", DiagnosticSeverity.Warning),
        ("PS2107", "RelationshipTargetInvalid", DiagnosticSeverity.Warning),
        ("PS2108", "UnexpectedRootElement", DiagnosticSeverity.Warning),
        ("PS2109", "IdListDuplicate", DiagnosticSeverity.Warning),
        ("PS2110", "NonIgnorableUnknownContent", DiagnosticSeverity.Warning),
        ("PS2111", "AlternateContentUnresolved", DiagnosticSeverity.Info),
        ("PS2112", "AlternateContentFallbackDropped", DiagnosticSeverity.Warning),
        ("PS2113", "UnreachablePartDropped", DiagnosticSeverity.Info),
        ("PS2114", "SettingsPartMissing", DiagnosticSeverity.Info),
        ("PS2115", "MacroContentDropped", DiagnosticSeverity.Warning),
        ("PS2116", "StrictIncompatibleContent", DiagnosticSeverity.Warning),
        ("PS2117", "ThumbnailStale", DiagnosticSeverity.Info),
        ("PS2118", "VariantMismatch", DiagnosticSeverity.Info),
        ("PS2119", "SlideNotListed", DiagnosticSeverity.Warning),
        ("PS2120", "LayoutNotListed", DiagnosticSeverity.Warning),
        ("PS2121", "MasterWithoutLayouts", DiagnosticSeverity.Warning),
        ("PS2122", "ThumbnailRejected", DiagnosticSeverity.Warning),
    ];

    // Section 6.10: the codes of the rows, and the rows marked "Strict fails: Yes".
    private static readonly string[] s_rowCodes =
        ["PS2101", "PS2102", "PS2103", "PS2104", "PS2105", "PS2106", "PS2107", "PS2108", "PS2109", "PS2110", "PS2111", "PS2113", "PS2114", "PS2118", "PS2119", "PS2120", "PS2121"];

    private static readonly string[] s_strictFailCodes =
        ["PS2101", "PS2102", "PS2103", "PS2104", "PS2105", "PS2106", "PS2107", "PS2108", "PS2109", "PS2110", "PS2119", "PS2120", "PS2121"];

    // ---- registration of PS2101 to PS2122 -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Descriptors_PS2101ToPS2122_AreRegisteredWithTheNamesAndSeveritiesOfSection81()
    {
        DiagnosticDescriptor[] registered =
        [
            DiagnosticDescriptors.ContentTypeMissing, DiagnosticDescriptors.ContentTypeMismatch, DiagnosticDescriptors.PartUnreadable,
            DiagnosticDescriptors.RelationshipTargetMissing, DiagnosticDescriptors.PartNameConflict, DiagnosticDescriptors.RelationshipIdDuplicate,
            DiagnosticDescriptors.RelationshipTargetInvalid, DiagnosticDescriptors.UnexpectedRootElement, DiagnosticDescriptors.IdListDuplicate,
            DiagnosticDescriptors.NonIgnorableUnknownContent, DiagnosticDescriptors.AlternateContentUnresolved,
            DiagnosticDescriptors.AlternateContentFallbackDropped, DiagnosticDescriptors.UnreachablePartDropped, DiagnosticDescriptors.SettingsPartMissing,
            DiagnosticDescriptors.MacroContentDropped, DiagnosticDescriptors.StrictIncompatibleContent, DiagnosticDescriptors.ThumbnailStale,
            DiagnosticDescriptors.VariantMismatch, DiagnosticDescriptors.SlideNotListed, DiagnosticDescriptors.LayoutNotListed,
            DiagnosticDescriptors.MasterWithoutLayouts, DiagnosticDescriptors.ThumbnailRejected,
        ];

        Assert.AreEqual(22, registered.Length);
        for (int i = 0; i < s_table.Length; i++)
        {
            Assert.AreEqual(s_table[i].Code, registered[i].Code.Value);
            Assert.AreEqual(s_table[i].Name, registered[i].Name, s_table[i].Code);
            Assert.AreEqual(s_table[i].Severity, registered[i].DefaultSeverity, s_table[i].Code);
        }
    }

    // ---- the catalog ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Rows_AreTheRowsOfSection610InCodeOrder()
    {
        CollectionAssert.AreEqual(s_rowCodes, RepairCatalog.Rows.Select(static row => row.Code.Value).ToArray());
        Assert.IsTrue(RepairCatalog.Rows.All(static row => row.Trigger.Length > 0 && row.Repair.Length > 0));
    }

    [TestMethod]
    public void Rows_TextOfSelectedRows_IsTheCatalogText()
    {
        Assert.IsTrue(RepairCatalog.TryGet(DiagnosticCode.Parse("PS2105"), out RepairRow? conflict));
        Assert.AreEqual("Part names equal ignoring case", conflict!.Trigger);
        Assert.AreEqual("Ignore the later part", conflict.Repair);

        Assert.IsTrue(RepairCatalog.TryGet(DiagnosticCode.Parse("PS2121"), out RepairRow? master));
        Assert.AreEqual("Master without layouts", master!.Trigger);
        Assert.AreEqual("Add a blank layout from the default content", master.Repair);
    }

    [TestMethod]
    public void FailsUnderStrict_AllCodesOfTheChapter_FollowTheStrictColumn()
    {
        for (int number = 2101; number <= 2122; number++)
        {
            string code = "PS" + number.ToString(CultureInfo.InvariantCulture);
            var parsed = DiagnosticCode.Parse(code, CultureInfo.InvariantCulture);
            bool expected = s_strictFailCodes.Contains(code);

            Assert.AreEqual(expected, RepairCatalog.FailsUnderStrict(parsed), code);
            Assert.AreEqual(expected, RepairingDiagnosticsSink.FailsUnderStrict(parsed), code + " in the sink");
            Assert.AreEqual(s_rowCodes.Contains(code), RepairCatalog.IsRepair(parsed), code + " is a row");
        }
    }

    [TestMethod]
    public void TryGet_DefaultAndForeignCodes_FindNothing()
    {
        Assert.IsFalse(RepairCatalog.TryGet(default, out RepairRow? none));
        Assert.IsNull(none);
        Assert.IsFalse(RepairCatalog.IsRepair(DiagnosticCode.Parse("PS0701")));
        Assert.IsFalse(RepairCatalog.FailsUnderStrict(default));
    }

    // ---- once per (code, part) -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Report_SameCodeAndPartTwice_RaisesOneDiagnosticAndCountsTheRepeat()
    {
        var sink = new RecordingDiagnosticsSink();
        var log = new RepairLog(new DiagnosticsReporter(sink));

        Assert.IsTrue(log.Report(DiagnosticDescriptors.RelationshipTargetMissing, SlideA));
        Assert.IsFalse(log.Report(DiagnosticDescriptors.RelationshipTargetMissing, SlideA));
        Assert.IsFalse(log.Report(DiagnosticDescriptors.RelationshipTargetMissing, SlideA));

        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS2104", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(SlideA, sink.Diagnostics[0].Location!.PartName);
        Assert.AreEqual(1, log.Count);
        LoadRepair repair = log.Snapshot().Single();
        Assert.AreEqual(3, repair.Occurrences);
    }

    [TestMethod]
    public void Report_OtherPartOrOtherCode_IsReportedAgainInOrderOfFirstOccurrence()
    {
        var sink = new RecordingDiagnosticsSink();
        var log = new RepairLog(new DiagnosticsReporter(sink));

        Assert.IsTrue(log.Report(DiagnosticDescriptors.RelationshipTargetMissing, SlideA));
        Assert.IsTrue(log.Report(DiagnosticDescriptors.RelationshipTargetMissing, SlideB));
        Assert.IsTrue(log.Report(DiagnosticDescriptors.RelationshipIdDuplicate, SlideA));
        Assert.IsFalse(log.Report(DiagnosticDescriptors.RelationshipTargetMissing, SlideB));

        AssertSequence(sink.Diagnostics.Select(static d => d.Code.Value).ToArray(), "PS2104", "PS2104", "PS2106");
        AssertSequence(sink.Diagnostics.Select(static d => d.Location!.PartName).ToArray(), SlideA, SlideB, SlideA);
        LoadRepair[] repairs = [.. log.Snapshot()];
        AssertSequence(repairs.Select(static r => r.Occurrences).ToArray(), 1, 2, 1);
        AssertSequence(repairs.Select(static r => r.Name).ToArray(), "RelationshipTargetMissing", "RelationshipTargetMissing", "RelationshipIdDuplicate");
    }

    [TestMethod]
    public void Report_PartNamesCompareOrdinally()
    {
        var sink = new RecordingDiagnosticsSink();
        var log = new RepairLog(new DiagnosticsReporter(sink));

        Assert.IsTrue(log.Report(DiagnosticDescriptors.IdListDuplicate, "/ppt/presentation.xml"));
        Assert.IsTrue(log.Report(DiagnosticDescriptors.IdListDuplicate, "/ppt/Presentation.xml"));

        Assert.AreEqual(2, sink.Count);
    }

    [TestMethod]
    public void Report_CodeThatIsNotARow_IsRefused()
    {
        var sink = new RecordingDiagnosticsSink();
        var log = new RepairLog(new DiagnosticsReporter(sink));

        // PS2115 (macro content dropped) and PS2122 (thumbnail rejected) belong to the writer, and PS0701 to chapter 07.
        Assert.ThrowsExactly<ArgumentException>(() => log.Report(DiagnosticDescriptors.MacroContentDropped, "/ppt/vbaProject.bin"));
        Assert.ThrowsExactly<ArgumentException>(() => log.Report(DiagnosticDescriptors.ThumbnailRejected, "/docProps/thumbnail.jpeg"));
        Assert.ThrowsExactly<ArgumentException>(() => log.Report(DiagnosticDescriptors.AlternateContentFallbackDropped, SlideA));
        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(0, log.Count);
    }

    [TestMethod]
    public void Constructors_Null_Throw()
    {
        var log = new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink()));

        Assert.ThrowsExactly<ArgumentNullException>(() => new RepairLog(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => log.Report(null!, SlideA));
        Assert.ThrowsExactly<ArgumentNullException>(() => log.Report(DiagnosticDescriptors.IdListDuplicate, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LoadReportBuilder(null!));
    }

    // ---- strict escalation ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Strict_RowsMarkedStrictFails_AbortTheLoadWithTheCodeOfTheRepair()
    {
        foreach (string code in s_strictFailCodes)
        {
            var sink = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Strict });
            var log = new RepairLog(sink.Reporter);
            DiagnosticDescriptor descriptor = RepairCatalog.Rows.Single(row => row.Code.Value == code).Descriptor;

            CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
            {
                log.Report(descriptor, SlideA);
                return 0;
            }));

            Assert.AreEqual(code, thrown.Code.Value);
        }
    }

    [TestMethod]
    public void Strict_RowsNotMarked_AreReportedAndTheLoadSucceeds()
    {
        string[] lenient = [.. s_rowCodes.Except(s_strictFailCodes)];
        Assert.AreEqual(4, lenient.Length);

        foreach (string code in lenient)
        {
            var collected = new CollectingDiagnosticsSink();
            var sink = RepairingDiagnosticsSink.Create(
                new LoadOptions { Repair = RepairPolicy.Strict, Diagnostics = DiagnosticsOptions.Default with { Sink = collected } });
            var log = new RepairLog(sink.Reporter);
            DiagnosticDescriptor descriptor = RepairCatalog.Rows.Single(row => row.Code.Value == code).Descriptor;

            int result = sink.Run(() =>
            {
                log.Report(descriptor, SlideA);
                return 9;
            });

            Assert.AreEqual(9, result, code);
            Assert.IsNull(sink.Violation, code);
            Assert.AreEqual(1, collected.Count, code);
        }
    }

    [TestMethod]
    public void Repair_RowsMarkedStrictFails_AreReportedAndTheLoadSucceeds()
    {
        var collected = new CollectingDiagnosticsSink();
        var sink = RepairingDiagnosticsSink.Create(
            new LoadOptions { Repair = RepairPolicy.Repair, Diagnostics = DiagnosticsOptions.Default with { Sink = collected } });
        var log = new RepairLog(sink.Reporter);

        int result = sink.Run(() =>
        {
            log.Report(DiagnosticDescriptors.PartNameConflict, "/ppt/media/Image1.png");
            return 3;
        });

        Assert.AreEqual(3, result);
        Assert.AreEqual(1, collected.Count);
        Assert.AreEqual("PS2105", collected.Diagnostics[0].Code.Value);
    }

    // ---- the report -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Empty_HasNothingAndAnEmptyConversionReport()
    {
        LoadReport report = LoadReport.Empty;

        Assert.AreEqual(0, report.Repairs.Count);
        Assert.AreEqual(0, report.Preserved.Count);
        Assert.AreEqual(0, report.LazyParts.Count);
        Assert.AreEqual(0, report.Timings.Count);
        Assert.AreEqual(0, report.Conversion.Losses.Count);
        Assert.AreEqual(DocumentFormat.Unknown, report.Conversion.SourceFormat);
        Assert.AreEqual(TimeSpan.Zero, report.TotalElapsed);
        Assert.AreEqual(0, report.StrictViolations);
        Assert.AreEqual(0, report.ParsedLazyPartCount);
        Assert.AreEqual(0, report.GetPreservedCount(PreservedContentKind.Part));
        Assert.AreEqual(TimeSpan.Zero, report.GetElapsed("parse"));
    }

    [TestMethod]
    public void Build_RepairsAreListedWithCodePartDescriptionAndStrictFlag()
    {
        var log = new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        log.Report(DiagnosticDescriptors.UnreachablePartDropped, "/ppt/orphan.xml");
        log.Report(DiagnosticDescriptors.SlideNotListed, SlideB);
        log.Report(DiagnosticDescriptors.SlideNotListed, SlideB);
        log.Report(DiagnosticDescriptors.VariantMismatch, "/ppt/presentation.xml");
        LoadReport report = new LoadReportBuilder(log).Build();

        LoadRepair[] repairs = [.. report.Repairs];
        AssertSequence(repairs.Select(static r => r.Code.Value).ToArray(), "PS2113", "PS2119", "PS2118");
        AssertSequence(repairs.Select(static r => r.PartName).ToArray(), "/ppt/orphan.xml", SlideB, "/ppt/presentation.xml");
        AssertSequence(repairs.Select(static r => r.Description).ToArray(), "Not loaded, not written", "Ignore it", "Content type wins");
        AssertSequence(repairs.Select(static r => r.StrictFails).ToArray(), false, true, false);
        AssertSequence(repairs.Select(static r => r.Occurrences).ToArray(), 1, 2, 1);
        CollectionAssert.AreEqual(
            new[] { DiagnosticSeverity.Info, DiagnosticSeverity.Warning, DiagnosticSeverity.Info },
            repairs.Select(static r => r.Severity).ToArray());
        Assert.AreEqual(1, report.StrictViolations);
    }

    [TestMethod]
    public void Build_ReportIsASnapshot()
    {
        var log = new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var builder = new LoadReportBuilder(log);
        log.Report(DiagnosticDescriptors.IdListDuplicate, "/ppt/presentation.xml");
        LoadReport first = builder.Build();

        log.Report(DiagnosticDescriptors.IdListDuplicate, "/ppt/presProps.xml");
        builder.AddPreserved(PreservedContentKind.Part);

        Assert.AreEqual(1, first.Repairs.Count);
        Assert.AreEqual(0, first.Preserved.Count);
        Assert.AreEqual(2, builder.Build().Repairs.Count);
        Assert.AreSame(log, builder.Repairs);
    }

    [TestMethod]
    public void Preserved_CountsAccumulatePerKindAndListInKindOrder()
    {
        var builder = new LoadReportBuilder(new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink())));
        builder.AddPreserved(PreservedContentKind.Extension, 3);
        builder.AddPreserved(PreservedContentKind.Part);
        builder.AddPreserved(PreservedContentKind.Extension, 4);
        builder.AddPreserved(PreservedContentKind.AlternateContent, 2);

        LoadReport report = builder.Build();

        CollectionAssert.AreEqual(
            new[] { PreservedContentKind.Part, PreservedContentKind.Extension, PreservedContentKind.AlternateContent },
            report.Preserved.Select(static p => p.Kind).ToArray());
        AssertSequence(report.Preserved.Select(static p => p.Count).ToArray(), 1, 7, 2);
        Assert.AreEqual(7, report.GetPreservedCount(PreservedContentKind.Extension));
        Assert.AreEqual(0, report.GetPreservedCount(PreservedContentKind.Attribute));
    }

    [TestMethod]
    public void Preserved_InvalidArguments_Throw()
    {
        var builder = new LoadReportBuilder(new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink())));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AddPreserved((PreservedContentKind)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AddPreserved(PreservedContentKind.Part, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AddPreserved(PreservedContentKind.Part, -1));
    }

    [TestMethod]
    public void Timings_StagesAreSummedAndListedInOrderOfFirstRun()
    {
        var clock = new StepClock();
        var builder = new LoadReportBuilder(new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink())), time: clock);

        using (builder.Time(LoadStages.Container))
        {
            clock.Advance(TimeSpan.FromMilliseconds(30));
        }

        using (builder.Time(LoadStages.Graph))
        {
            clock.Advance(TimeSpan.FromMilliseconds(5));
        }

        using (builder.Time(LoadStages.Container))
        {
            clock.Advance(TimeSpan.FromMilliseconds(12));
        }

        builder.AddElapsed(LoadStages.Parse, TimeSpan.FromSeconds(2));

        LoadReport report = builder.Build();

        AssertSequence(report.Timings.Select(static t => t.Stage).ToArray(), "container", "graph", "parse");
        CollectionAssert.AreEqual(
            new[] { TimeSpan.FromMilliseconds(42), TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(2) },
            report.Timings.Select(static t => t.Elapsed).ToArray());
        Assert.AreEqual(TimeSpan.FromMilliseconds(2047), report.TotalElapsed);
        Assert.AreEqual(TimeSpan.FromMilliseconds(5), report.GetElapsed("graph"));
        Assert.AreEqual(TimeSpan.Zero, report.GetElapsed("model"));
        Assert.ThrowsExactly<ArgumentNullException>(() => report.GetElapsed(null!));
    }

    [TestMethod]
    public void Timings_NegativeOrNullArguments_Throw()
    {
        var builder = new LoadReportBuilder(new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink())));

        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Time(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.AddElapsed(null!, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AddElapsed("parse", TimeSpan.FromTicks(-1)));
    }

    [TestMethod]
    public void LazyParts_ListAttachedPartsAndWhichWereParsed()
    {
        OpcBuilder deck = new();
        deck.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        BuilderPart main = new("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation/>");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml");
        main.AddRelationship(Odr + "chart", "charts/chart2.xml");
        main.AddRelationship(Odr + "chart", "charts/chart1.xml");
        deck.AddPart(main);
        deck.AddPart(new BuilderPart(SlideA, Pml + "slide+xml", "<p:sld/>"));
        deck.AddPart(new BuilderPart("/ppt/charts/chart1.xml", ChartType, "<c:chartSpace/>"));
        deck.AddPart(new BuilderPart("/ppt/charts/chart2.xml", ChartType, "<c:chartSpace/>"));

        using var source = new MemoryStream(deck.Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using var blobs = new BlobStore();
        var graph = PartGraph.Build(package, scope);
        var registry = new LazyPartRegistry(scope, blobs);
        registry.Register(PartKind.Chart, static _ => new object());
        registry.AttachAll(PartDispatcher.DispatchAll(graph, scope));
        var builder = new LoadReportBuilder(new RepairLog(scope.Diagnostics), registry);

        // The relationships of the main part are listed chart2 before chart1, so the registry holds them in that (breadth-first) order.
        LoadReport before = builder.Build();
        AssertSequence(before.LazyParts.Select(static p => p.PartName).ToArray(), "/ppt/charts/chart2.xml", "/ppt/charts/chart1.xml");
        Assert.IsTrue(before.LazyParts.All(static p => p.Kind == "Chart" && !p.IsParsed));
        Assert.AreEqual(0, before.ParsedLazyPartCount);

        Assert.IsTrue(registry.TryGet(PartName.Parse("/ppt/charts/chart1.xml"), out LazyPart? chart1));
        _ = chart1!.Value;

        LoadReport after = builder.Build();
        AssertSequence(after.LazyParts.Select(static p => p.IsParsed).ToArray(), false, true);
        Assert.AreEqual(1, after.ParsedLazyPartCount);
        Assert.AreEqual(0, before.ParsedLazyPartCount, "The earlier report is a snapshot.");
    }

    [TestMethod]
    public void Conversion_IsCarriedAsAMemberAndReplacedByWithConversion()
    {
        var builder = new LoadReportBuilder(new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink())));
        builder.AddPreserved(PreservedContentKind.Element, 5);
        var conversion = new ConversionReport(DocumentFormat.Ppt, DocumentFormat.Unknown, []);

        LoadReport withConversion = builder.Build(conversion);
        LoadReport replaced = builder.Build().WithConversion(conversion);

        Assert.AreSame(conversion, withConversion.Conversion);
        Assert.AreSame(conversion, replaced.Conversion);
        Assert.AreEqual(5, replaced.GetPreservedCount(PreservedContentKind.Element));
        Assert.ThrowsExactly<ArgumentNullException>(() => replaced.WithConversion(null!));
    }

    // ---- Presentation.LoadReport ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Presentation_LoadReport_IsEmptyUntilAReportIsSetAndSetDoesNotChangeTheVersion()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;
        Assert.AreSame(LoadReport.Empty, presentation.LoadReport);

        var log = new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        log.Report(DiagnosticDescriptors.PartNameConflict, "/ppt/media/Image1.png");
        LoadReport report = new LoadReportBuilder(log).Build();
        presentation.SetLoadReport(report);

        Assert.AreSame(report, presentation.LoadReport);
        Assert.AreEqual(version, presentation.Version);
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.SetLoadReport(null!));
    }

    [TestMethod]
    public void Presentation_SetConversionReport_KeepsTheRestOfTheReport()
    {
        using var presentation = Presentation.Create();
        var log = new RepairLog(new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        log.Report(DiagnosticDescriptors.PartNameConflict, "/ppt/media/Image1.png");
        presentation.SetLoadReport(new LoadReportBuilder(log).Build());
        var conversion = new ConversionReport(DocumentFormat.Ppt, DocumentFormat.Unknown, []);

        presentation.SetConversionReport(conversion);

        Assert.AreSame(conversion, presentation.LoadReport.Conversion);
        Assert.AreEqual(1, presentation.LoadReport.Repairs.Count);
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // A clock that moves only when a test says so, with a frequency of one tick per millisecond so that the arithmetic of the tests is exact.
    private sealed class StepClock : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp()
        {
            return _timestamp;
        }

        public void Advance(TimeSpan by)
        {
            _timestamp += (long)by.TotalMilliseconds;
        }
    }
}
