// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of the format hint (<see cref="FormatHint"/>, FR-DOM-301, PS0719) and of the repair policy
/// (<see cref="RepairingDiagnosticsSink"/>, FR-DOM-304, spec 07 section 8.1) for T07.15.02. A fake reader reports repairs through the
/// reporter of the load the way a format reader does.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RepairPolicyTests
{
    // The codes that spec 07 section 8.1 lists, written out from the table: warnings, then information.
    private static readonly string[] s_exemptWarnings = ["PS0717", "PS0718", "PS0721"];
    private static readonly string[] s_informationCodes = ["PS0710", "PS0713", "PS0716"];
    private static readonly int[] s_failingNumbers = [701, 702, 703, 704, 705, 706, 707, 708, 709, 711, 712, 714, 715, 719, 720, 722, 723, 801, 807, 2101, 2110, 2119, 2121];
    private static readonly DetectedFormat[] s_unplacedDetections = [DetectedFormat.EncryptedOoxml, DetectedFormat.EncryptedPpt, DetectedFormat.Unknown];

    private static string Code(int number)
    {
        return "PS" + number.ToString("D4", CultureInfo.InvariantCulture);
    }

    private static Diagnostic Repair(string code, string message = "repaired", DiagnosticSeverity severity = DiagnosticSeverity.Warning, DiagnosticLocation? location = null)
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse(code, CultureInfo.InvariantCulture),
            Severity = severity,
            Category = DiagnosticCategory.SourceCorruption,
            Message = message,
            Location = location,
        };
    }

    private static RepairingDiagnosticsSink Create(RepairPolicy policy, out CollectingDiagnosticsSink inner, Func<DiagnosticsOptions, DiagnosticsOptions>? configure = null)
    {
        inner = new CollectingDiagnosticsSink();
        DiagnosticsOptions diagnostics = DiagnosticsOptions.Default with { Sink = inner };
        if (configure is not null)
        {
            diagnostics = configure(diagnostics);
        }

        return RepairingDiagnosticsSink.Create(new LoadOptions { Repair = policy, Diagnostics = diagnostics });
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    // ---- Which codes fail under Strict ----

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void FailsUnderStrict_ChapterSevenCodes_AreTheWarningsOfSection81ExceptTheExemptOnes()
    {
        for (int number = 701; number <= 723; number++)
        {
            string code = Code(number);
            bool expected = !s_exemptWarnings.Contains(code) && !s_informationCodes.Contains(code);

            Assert.AreEqual(expected, RepairingDiagnosticsSink.FailsUnderStrict(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture)), code);
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void FailsUnderStrict_ChapterSevenFailingCodes_AreWarningsInTheRegistry()
    {
        for (int number = 701; number <= 723; number++)
        {
            var code = DiagnosticCode.Parse(Code(number), CultureInfo.InvariantCulture);
            Assert.IsTrue(CodeCatalog.TryGet(code, out CodeInfo? info), code.Value);

            Assert.AreEqual(
                info.Severity == DiagnosticSeverity.Warning && !s_exemptWarnings.Contains(code.Value),
                RepairingDiagnosticsSink.FailsUnderStrict(code),
                code.Value);
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void FailsUnderStrict_ExemptCodes_NeverFail()
    {
        foreach (string code in s_exemptWarnings.Concat(["PS0716"]))
        {
            Assert.IsFalse(RepairingDiagnosticsSink.FailsUnderStrict(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture)), code);
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void FailsUnderStrict_ThemeRepairsOfChapterEight_FailExceptTheInformationCodes()
    {
        for (int number = 801; number <= 810; number++)
        {
            Assert.AreEqual(number <= 807, RepairingDiagnosticsSink.FailsUnderStrict(DiagnosticCode.Parse(Code(number), CultureInfo.InvariantCulture)), Code(number));
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void FailsUnderStrict_RepairCatalogOfChapterTwentyOne_FailsWhereTheTableSaysStrictFails()
    {
        // Spec 21 section 6.10: PS2101 to PS2110 and PS2119 to PS2121 fail under Strict; PS2111, PS2113, PS2114 and PS2118 do not.
        // PS2112, PS2115, PS2116, PS2117 and PS2122 are not repairs of the catalog.
        int[] failing = [2101, 2102, 2103, 2104, 2105, 2106, 2107, 2108, 2109, 2110, 2119, 2120, 2121];
        for (int number = 2101; number <= 2122; number++)
        {
            Assert.AreEqual(failing.Contains(number), RepairingDiagnosticsSink.FailsUnderStrict(DiagnosticCode.Parse(Code(number), CultureInfo.InvariantCulture)), Code(number));
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void FailsUnderStrict_OtherCodesAndTheDefaultCode_DoNotFail()
    {
        Assert.IsFalse(RepairingDiagnosticsSink.FailsUnderStrict(default));
        Assert.IsFalse(RepairingDiagnosticsSink.FailsUnderStrict(DiagnosticCode.Parse("PS0501", CultureInfo.InvariantCulture)));
        Assert.IsFalse(RepairingDiagnosticsSink.FailsUnderStrict(DiagnosticCode.Parse("PS0553", CultureInfo.InvariantCulture)));
        Assert.IsFalse(RepairingDiagnosticsSink.FailsUnderStrict(DiagnosticCode.Parse("PS0724", CultureInfo.InvariantCulture)));
    }

    // ---- Strict: a fake reader that reports repairs ----

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_RepairBeforeACheckpoint_FailsWithCorruptDocumentAndTheCodeOfTheRepair()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out CollectingDiagnosticsSink inner);
        bool readerContinued = false;

        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0701", "The slide ID 3 was duplicated."));
            sink.Reporter.ThrowIfAborted();
            readerContinued = true;
            return 7;
        }));

        Assert.IsFalse(readerContinued);
        Assert.AreEqual("PS0701", thrown.Code.Value);
        Assert.Contains("PS0701", thrown.Message);
        Assert.Contains("The slide ID 3 was duplicated.", thrown.Message);
        Assert.Contains("RepairPolicy.Strict", thrown.Message);
        Diagnostic[] seen = [.. inner.Diagnostics.Where(static diagnostic => diagnostic.Code.Value == "PS0701")];
        Assert.AreEqual(2, seen.Length, "The caller's sink sees the repair, then the failure.");
        Assert.AreEqual(DiagnosticSeverity.Warning, seen[0].Severity);
        Assert.AreEqual("The slide ID 3 was duplicated.", seen[0].Message);
        Assert.AreEqual(DiagnosticSeverity.Error, seen[1].Severity);
        Assert.AreEqual(thrown.Reason, seen[1].Message);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_ReaderThatReturnsWithoutACheckpoint_StillFails()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);

        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0714"));
            return "loaded";
        }));

        Assert.AreEqual("PS0714", thrown.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_EveryFailingCode_FailsTheLoad()
    {
        foreach (int number in s_failingNumbers)
        {
            RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);

            CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
            {
                sink.Reporter.Report(Repair(Code(number)));
                return 0;
            }));

            Assert.AreEqual(Code(number), thrown.Code.Value);
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_ExemptCodesAndInformation_LetTheLoadSucceedAndReachTheSink()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out CollectingDiagnosticsSink inner);

        int result = sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0716", "dropped", DiagnosticSeverity.Info));
            sink.Reporter.Report(Repair("PS0717", "link"));
            sink.Reporter.Report(Repair("PS0718", "macro"));
            sink.Reporter.Report(Repair("PS0721", "comment"));
            sink.Reporter.Report(Repair("PS0710", "placeholder", DiagnosticSeverity.Info));
            sink.Reporter.ThrowIfAborted();
            return 42;
        });

        Assert.AreEqual(42, result);
        Assert.IsNull(sink.Violation);
        string[] expected = ["PS0716", "PS0717", "PS0718", "PS0721", "PS0710"];
        CollectionAssert.AreEqual(expected, Codes(inner));
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_TwoRepairs_ReportsTheFirstOne()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);

        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0706"));
            sink.Reporter.Report(Repair("PS0701"));
            return 0;
        }));

        Assert.AreEqual("PS0706", thrown.Code.Value);
        Assert.AreEqual("PS0706", sink.Violation!.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_RepairWithALocation_CarriesTheLocationIntoTheException()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);
        var location = new DiagnosticLocation(PartName: "/ppt/presentation.xml", ByteOffset: 120);

        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0712", "clamped", location: location));
            return 0;
        }));

        Assert.AreEqual("/ppt/presentation.xml", thrown.PartName);
        Assert.AreEqual(120L, thrown.Offset);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_ThrowIfViolated_ThrowsOnlyAfterARepair()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);
        sink.ThrowIfViolated();

        sink.Reporter.Report(Repair("PS0704"));

        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(sink.ThrowIfViolated);
        Assert.AreEqual("PS0704", thrown.Code.Value);
    }

    // ---- Strict and the options of the caller ----

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_CallersMinimumSeverityError_StillFailsAndShowsTheCallerNothing()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out CollectingDiagnosticsSink inner, static options => options with { MinimumSeverity = DiagnosticSeverity.Error });

        Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0702"));
            return 0;
        }));

        Diagnostic failure = Assert.ContainsSingle(inner.Diagnostics);
        Assert.AreEqual(DiagnosticSeverity.Error, failure.Severity, "The caller asked to see errors only: it sees the failure, not the repair.");
        Assert.AreEqual("PS0702", failure.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_SuppressedRepairCode_StillFailsButIsNotShownToTheCaller()
    {
        var suppressed = DiagnosticCode.Parse("PS0701", CultureInfo.InvariantCulture);
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out CollectingDiagnosticsSink inner, options => options with { Suppressed = new HashSet<DiagnosticCode> { suppressed } });

        Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0701"));
            return 0;
        }));

        Assert.AreEqual(0, inner.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_SuppressedExemptCode_StaysSuppressedAndDoesNotFail()
    {
        var suppressed = DiagnosticCode.Parse("PS0717", CultureInfo.InvariantCulture);
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out CollectingDiagnosticsSink inner, options => options with { Suppressed = new HashSet<DiagnosticCode> { suppressed } });

        sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0717"));
            return 0;
        });

        Assert.AreEqual(0, inner.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_SeverityOverrideThatLowersARepair_StillFails()
    {
        var code = DiagnosticCode.Parse("PS0720", CultureInfo.InvariantCulture);
        RepairingDiagnosticsSink sink = Create(
            RepairPolicy.Strict,
            out CollectingDiagnosticsSink inner,
            options => options with
            {
                MinimumSeverity = DiagnosticSeverity.Warning,
                SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [code] = DiagnosticSeverity.Info },
            });

        Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0720"));
            return 0;
        }));

        Assert.AreEqual(0, inner.Count, "The override put the repair below the minimum severity of the caller.");
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_CallersAbortAnswerForAnotherCode_StopsTheLoadWithoutBecomingACorruptDocument()
    {
        DiagnosticsOptions diagnostics = DiagnosticsOptions.Default with
        {
            Sink = DiagnosticsSinks.Callback(diagnostic => diagnostic.Code.Value == "PS0717" ? DiagnosticAction.Abort : DiagnosticAction.Continue),
        };
        var sink = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Strict, Diagnostics = diagnostics });

        Assert.Throws<DiagnosticAbortedException>(() => sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0717"));
            sink.Reporter.ThrowIfAborted();
            return 0;
        }));

        Assert.IsNull(sink.Violation);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_ErrorOfAnotherCode_IsNotARepair()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out CollectingDiagnosticsSink inner);

        int result = sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0553", "changed", DiagnosticSeverity.Error));
            return 5;
        });

        Assert.AreEqual(5, result);
        Assert.AreEqual(1, inner.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_ExceptionOfTheReader_PassesThroughUnchanged()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => sink.Run<int>(() => throw new InvalidOperationException("reader failed")));

        Assert.AreEqual("reader failed", thrown.Message);
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_OtherExceptionOfTheReaderAfterARepair_IsNotReplaced()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);

        Assert.Throws<InvalidOperationException>(() => sink.Run<int>(() =>
        {
            sink.Reporter.Report(Repair("PS0701"));
            throw new InvalidOperationException("reader failed");
        }));
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Strict_PolicyAndWantedSeverities_AreStrictAndEverySeverity()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);

        Assert.AreEqual(RepairPolicy.Strict, sink.Policy);
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Info));
        Assert.IsTrue(sink.Reporter.IsEnabled(DiagnosticCode.Parse("PS0701", CultureInfo.InvariantCulture), DiagnosticSeverity.Warning), "A repair is never skipped at its raise site, even with the Null sink.");
    }

    // ---- Repair (the default) ----

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Repair_Default_RepairsAndWarnsWithoutFailing()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Repair, out CollectingDiagnosticsSink inner);

        int result = sink.Run(() =>
        {
            sink.Reporter.Report(Repair("PS0701"));
            sink.Reporter.Report(Repair("PS0801"));
            sink.Reporter.Report(Repair("PS2101"));
            sink.Reporter.ThrowIfAborted();
            return 9;
        });

        Assert.AreEqual(9, result);
        Assert.IsNull(sink.Violation);
        Assert.AreEqual(RepairPolicy.Repair, sink.Policy);
        string[] expected = ["PS0701", "PS0801", "PS2101"];
        CollectionAssert.AreEqual(expected, Codes(inner));
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Repair_WithTheDefaultNullSink_KeepsTheCheapDisabledCheck()
    {
        var sink = RepairingDiagnosticsSink.Create(new LoadOptions());

        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Info));
        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Warning));
        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Error));
    }

    [TestMethod]
    [Requirement("FR-DOM-304")]
    public void Repair_CallersMinimumSeverityAndSuppression_AreAppliedByTheReporter()
    {
        var suppressed = DiagnosticCode.Parse("PS0702", CultureInfo.InvariantCulture);
        RepairingDiagnosticsSink sink = Create(
            RepairPolicy.Repair,
            out CollectingDiagnosticsSink inner,
            options => options with { MinimumSeverity = DiagnosticSeverity.Warning, Suppressed = new HashSet<DiagnosticCode> { suppressed } });

        sink.Reporter.Report(Repair("PS0701", "info", DiagnosticSeverity.Info));
        sink.Reporter.Report(Repair("PS0702"));
        sink.Reporter.Report(Repair("PS0703"));

        string[] expected = ["PS0703"];

        CollectionAssert.AreEqual(expected, Codes(inner));
    }

    // ---- Create ----

    [TestMethod]
    public void Create_NullOptions_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => RepairingDiagnosticsSink.Create(null!));
    }

    [TestMethod]
    public void Create_InvalidDiagnosticsOptions_ThrowsNamingTheMember()
    {
        var options = new LoadOptions { Repair = RepairPolicy.Strict, Diagnostics = DiagnosticsOptions.Default with { MaxPerCode = 0 } };

        ArgumentException thrown = Assert.Throws<ArgumentException>(() => RepairingDiagnosticsSink.Create(options));

        Assert.AreEqual("MaxPerCode", thrown.ParamName);
    }

    [TestMethod]
    public void Run_NullReader_Throws()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Repair, out _);

        Assert.Throws<ArgumentNullException>(() => sink.Run<int>(null!));
    }

    [TestMethod]
    public void Report_NullDiagnostic_Throws()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out _);

        Assert.Throws<ArgumentNullException>(() => sink.Report(null!));
    }

    // ---- The format hint (FR-DOM-301, PS0719) ----

    private static DiagnosticsReporter NewReporter(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_HintDiffersFromTheDetectedFormat_UsesTheDetectedFormatAndWarnsPS0719()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        DocumentFormat format = FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Odp, reporter);

        Assert.AreEqual(DocumentFormat.Odp, format);
        Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS0719", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(DiagnosticCategory.MinorFormattingLoss, diagnostic.Category);
        Assert.Contains("Pptx", diagnostic.Message);
        Assert.Contains("Odp", diagnostic.Message);
        Assert.StartsWith("LoadOptions.Format differed from the detected format", diagnostic.Message);
        string[] expectedArguments = ["hint=Pptx", "detected=Odp"];
        CollectionAssert.AreEqual(expectedArguments, diagnostic.Arguments.Select(static pair => pair.Key + "=" + pair.Value).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_HintEqualsTheDetectedFormat_ReportsNothing()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        Assert.AreEqual(DocumentFormat.Pptm, FormatHint.Resolve(DocumentFormat.Pptm, DocumentFormat.Pptm, reporter));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_NoHint_UsesTheDetectedFormatWithoutAReport()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        Assert.AreEqual(DocumentFormat.Fodp, FormatHint.Resolve(null, DocumentFormat.Fodp, reporter));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_NothingDetected_UsesTheHintWithoutAReport()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        Assert.AreEqual(DocumentFormat.Odp, FormatHint.Resolve(DocumentFormat.Odp, (DocumentFormat?)null, reporter));
        Assert.AreEqual(DocumentFormat.Unknown, FormatHint.Resolve(null, (DocumentFormat?)null, reporter));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_HintOfUnknown_IsNoHint()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        Assert.AreEqual(DocumentFormat.Pptx, FormatHint.Resolve(DocumentFormat.Unknown, DocumentFormat.Pptx, reporter));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_RecognizedInputThatIsNotAPresentation_IsUnknownAndWarnsInsteadOfTrustingTheHint()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        DocumentFormat format = FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Unknown, reporter);

        Assert.AreEqual(DocumentFormat.Unknown, format);
        Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS0719", diagnostic.Code.Value);
        Assert.Contains("not a presentation format", diagnostic.Message);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_BinaryFamilyHintAmongPptPpsPot_IsTheDisambiguatorAndNotAMismatch()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        Assert.AreEqual(DocumentFormat.Pps, FormatHint.Resolve(DocumentFormat.Pps, DocumentFormat.Ppt, reporter));
        Assert.AreEqual(DocumentFormat.Pot, FormatHint.Resolve(DocumentFormat.Pot, DocumentFormat.Pps, reporter));
        Assert.AreEqual(0, sink.Count);

        Assert.AreEqual(DocumentFormat.Ppt, FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Ppt, reporter));
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_SameStructureOoxmlVariants_AreNotInterchangeable()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        Assert.AreEqual(DocumentFormat.Pptm, FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Pptm, reporter));
        Assert.AreEqual("PS0719", Assert.ContainsSingle(sink.Diagnostics).Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_SuppressedPS0719_IsNotDelivered()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink, Suppressed = new HashSet<DiagnosticCode> { DiagnosticCode.Parse("PS0719", CultureInfo.InvariantCulture) } }).CreateReporter();

        Assert.AreEqual(DocumentFormat.Odp, FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Odp, reporter));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_MismatchRepeated_IsDeliveredOnce()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        _ = FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Odp, reporter);
        _ = FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Odp, reporter);

        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_NullReporter_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Odp, null!));
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_WithADetectionResult_UsesTheMappedFormat()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        var detection = new DetectionResult(DetectedFormat.Odp, ContainerKind.Zip, false, DetectionConfidence.Certain, null, null, []);

        Assert.AreEqual(DocumentFormat.Odp, FormatHint.Resolve(DocumentFormat.Pptx, detection, reporter));
        Assert.AreEqual("PS0719", Assert.ContainsSingle(sink.Diagnostics).Code.Value);
        Assert.Throws<ArgumentNullException>(() => FormatHint.Resolve(null, (DetectionResult)null!, reporter));
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Resolve_EncryptedContainerAndUnknown_LeaveTheFormatToTheHint()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        foreach (DetectedFormat detected in s_unplacedDetections)
        {
            var detection = new DetectionResult(detected, ContainerKind.Cfb, detected != DetectedFormat.Unknown, DetectionConfidence.High, null, null, []);
            Assert.AreEqual(DocumentFormat.Pptx, FormatHint.Resolve(DocumentFormat.Pptx, detection, reporter), detected.ToString());
        }

        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void FromDetected_EveryDetectedFormat_MapsAsTheTableOfFormats()
    {
        var expected = new Dictionary<DetectedFormat, DocumentFormat?>
        {
            [DetectedFormat.Unknown] = null,
            [DetectedFormat.Pptx] = DocumentFormat.Pptx,
            [DetectedFormat.Pptm] = DocumentFormat.Pptm,
            [DetectedFormat.Ppsx] = DocumentFormat.Ppsx,
            [DetectedFormat.Ppsm] = DocumentFormat.Ppsm,
            [DetectedFormat.Potx] = DocumentFormat.Potx,
            [DetectedFormat.Potm] = DocumentFormat.Potm,
            [DetectedFormat.FlatOpcPresentation] = DocumentFormat.PptxFlatXml,
            [DetectedFormat.Ppt] = DocumentFormat.Ppt,
            [DetectedFormat.Pps] = DocumentFormat.Pps,
            [DetectedFormat.Pot] = DocumentFormat.Pot,
            [DetectedFormat.Ppt95] = DocumentFormat.Ppt95,
            [DetectedFormat.Odp] = DocumentFormat.Odp,
            [DetectedFormat.Otp] = DocumentFormat.Otp,
            [DetectedFormat.Fodp] = DocumentFormat.Fodp,
            [DetectedFormat.EncryptedOoxml] = null,
            [DetectedFormat.EncryptedPpt] = null,
        };

        foreach (DetectedFormat detected in Enum.GetValues<DetectedFormat>())
        {
            DocumentFormat? mapped = FormatHint.FromDetected(detected);
            if (expected.TryGetValue(detected, out DocumentFormat? want))
            {
                Assert.AreEqual(want, mapped, detected.ToString());
            }
            else
            {
                Assert.AreEqual(DocumentFormat.Unknown, mapped, detected + " is recognized but is not a presentation.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    [Requirement("FR-DOM-304")]
    public void Strict_FormatHintMismatch_FailsTheLoadWithPS0719()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Strict, out CollectingDiagnosticsSink inner);

        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() => FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Odp, sink.Reporter)));

        Assert.AreEqual("PS0719", thrown.Code.Value);
        string[] expectedCodes = ["PS0719", "PS0719"];
        CollectionAssert.AreEqual(expectedCodes, Codes(inner));
    }

    [TestMethod]
    [Requirement("FR-DOM-301")]
    public void Repair_FormatHintMismatch_WarnsAndLoads()
    {
        RepairingDiagnosticsSink sink = Create(RepairPolicy.Repair, out CollectingDiagnosticsSink inner);

        DocumentFormat format = sink.Run(() => FormatHint.Resolve(DocumentFormat.Pptx, DocumentFormat.Odp, sink.Reporter));

        Assert.AreEqual(DocumentFormat.Odp, format);
        string[] expected = ["PS0719"];
        CollectionAssert.AreEqual(expected, Codes(inner));
    }

    [TestMethod]
    public void Arguments_OfTheMismatchDiagnostic_AreAnImmutableArrayOfInvariantText()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);

        _ = FormatHint.Resolve(DocumentFormat.PptxFlatXml, DocumentFormat.Odp, reporter);

        ImmutableArray<KeyValuePair<string, string>> arguments = Assert.ContainsSingle(sink.Diagnostics).Arguments;
        Assert.AreEqual("PptxFlatXml", arguments[0].Value);
    }
}
