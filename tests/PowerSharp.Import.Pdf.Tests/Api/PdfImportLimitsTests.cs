// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Api;

/// <summary>
/// Tests of <see cref="PdfImportLimits"/> (T31.01.04, FR-IMP-500): the defaults and the behaviour on excess of the table in spec 31 section 8.2, the
/// validation of the record, and that the rules it hands out make a <see cref="LimitGuard"/> throw or truncate as the table says.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-500")]
public sealed class PdfImportLimitsTests
{
    private const long Mi = 1024 * 1024;
    private const long Gi = 1024 * Mi;

    // Spec 31 section 8.2 in order: kind, default, action on excess, the code that reports a reduction (null: none).
    private static readonly (PdfLimitKind Kind, long Default, LimitAction Action, string? Code)[] s_table =
    [
        (PdfLimitKind.MaxFileBytes, 2 * Gi, LimitAction.Fail, null),
        (PdfLimitKind.MaxObjects, 5_000_000, LimitAction.Fail, null),
        (PdfLimitKind.MaxXrefSections, 1_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxTrailerScanBytes, Mi, LimitAction.Clamp, null),
        (PdfLimitKind.MaxRepairScanBytes, 2 * Gi, LimitAction.Fail, null),
        (PdfLimitKind.MaxObjectNesting, 256, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxStringBytes, 32 * Mi, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxStreamDecodedBytes, 512 * Mi, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxTotalDecodedBytes, 4 * Gi, LimitAction.Fail, null),
        (PdfLimitKind.MaxDecompressionRatio, 1_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxObjectStreamObjects, 100_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxPages, 10_000, LimitAction.Fail, null),
        (PdfLimitKind.MaxPageTreeNodes, 1_000_000, LimitAction.Fail, null),
        (PdfLimitKind.MaxOperatorsPerPage, 10_000_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxGraphicsStateDepth, 256, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxFormDepth, 32, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxType3Depth, 8, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxPatternDepth, 8, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxImagePixels, 100_000_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxFunctionSamples, 16_777_216, LimitAction.Clamp, "PS3104"),
        (PdfLimitKind.MaxType4Operations, 100_000, LimitAction.Clamp, "PS3104"),
        (PdfLimitKind.MaxCMapRanges, 1_000_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxFonts, 10_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxGlyphsPerPage, 2_000_000, LimitAction.Clamp, "PS3119"),
        (PdfLimitKind.MaxTableCells, 10_000, LimitAction.Clamp, null),
        (PdfLimitKind.MaxPathStepsPerPage, 50_000_000, LimitAction.Clamp, "PS3119"),
    ];

    [TestMethod]
    public void Table_ListsEveryLimitOnce()
    {
        PdfLimitKind[] kinds = Enum.GetValues<PdfLimitKind>();

        Assert.HasCount(kinds.Length, s_table);
        CollectionAssert.AreEquivalent(kinds, s_table.Select(static row => row.Kind).ToArray());
    }

    [TestMethod]
    public void Default_CarriesTheValuesOfSpecSection82()
    {
        foreach ((PdfLimitKind kind, long value, _, _) in s_table)
        {
            Assert.AreEqual(value, PdfImportLimits.Default[kind].Value, kind.ToString());
        }

        Assert.AreEqual(new PdfImportLimits(), PdfImportLimits.Default);
        Assert.AreEqual(2 * Gi, PdfImportLimits.Default.MaxFileBytes);
        Assert.AreEqual(5_000_000, PdfImportLimits.Default.MaxObjects);
    }

    [TestMethod]
    public void Rule_NamesTheLimitAndStatesTheActionAndTheCodeOfSpecSection82()
    {
        foreach ((PdfLimitKind kind, _, LimitAction action, string? code) in s_table)
        {
            ImportLimit rule = PdfImportLimits.Default[kind];

            Assert.AreEqual("PdfImportLimits." + kind, rule.Id.Name);
            Assert.AreEqual(action, rule.OnExcess, kind.ToString());
            Assert.AreEqual(code, rule.Report.IsDefault ? null : rule.Report.Value, kind.ToString());
        }
    }

    [TestMethod]
    public void Rule_FollowsTheConfiguredValue()
    {
        var limits = new PdfImportLimits { MaxPages = 3, MaxObjectNesting = 4 };

        Assert.AreEqual(3, limits[PdfLimitKind.MaxPages].Value);
        Assert.AreEqual(4, limits[PdfLimitKind.MaxObjectNesting].Value);
        Assert.AreEqual(10_000, (limits with { MaxPages = 10_000 })[PdfLimitKind.MaxPages].Value);
        Assert.AreEqual(10_000, PdfImportLimits.Default[PdfLimitKind.MaxPages].Value);
    }

    [TestMethod]
    public void Setters_RejectValuesBelowTheSmallestMeaningfulOne()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfImportLimits { MaxFileBytes = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfImportLimits { MaxObjects = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfImportLimits { MaxPages = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfImportLimits { MaxDecompressionRatio = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfImportLimits { MaxFormDepth = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfImportLimits { MaxTableCells = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = PdfImportLimits.Default with { MaxImagePixels = -3 });
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfImportLimits { MaxStringBytes = 0 });
        Assert.AreEqual("MaxStringBytes", exception.ParamName);
    }

    [TestMethod]
    public void Setters_AcceptTheSmallestMeaningfulValue()
    {
        var limits = new PdfImportLimits { MaxPages = 1, MaxTableCells = 0, MaxFileBytes = 1 };

        Assert.AreEqual(1, limits.MaxPages);
        Assert.AreEqual(0, limits.MaxTableCells);
        Assert.AreEqual(1, limits.MaxFileBytes);
    }

    [TestMethod]
    public void Rule_UnknownKind_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = PdfImportLimits.Default[(PdfLimitKind)99]);
    }

    [TestMethod]
    public void Guard_LimitThatThrows_ThrowsAnExceptionThatNamesTheLimit()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var limits = new PdfImportLimits { MaxPages = 5 };

        Assert.AreEqual(LimitDecision.WithinLimit, guard.Check(limits[PdfLimitKind.MaxPages], 5));
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Check(limits[PdfLimitKind.MaxPages], 6));

        Assert.AreEqual("PdfImportLimits.MaxPages", exception.LimitId.Name);
        Assert.AreEqual(5, exception.ConfiguredValue);
        Assert.AreEqual(6, exception.ObservedValue);
    }

    [TestMethod]
    public void Guard_LimitThatTruncates_ReportsPS3119AndGoesOn()
    {
        var sink = new CollectingDiagnosticsSink();
        var guard = new LimitGuard(new DiagnosticsReporter(sink), CancellationToken.None);
        var limits = new PdfImportLimits { MaxStringBytes = 16 };

        Assert.AreEqual(LimitDecision.Clamp, guard.Check(limits[PdfLimitKind.MaxStringBytes], 17));

        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS3119", reported.Code.Value);
        Assert.AreEqual("PdfImportLimits.MaxStringBytes", reported.Arguments.Single(static a => a.Key == "limit").Value);
    }

    [TestMethod]
    public void Guard_TotalDecodedBytes_AreChargedAcrossStreams()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        ImportLimit total = new PdfImportLimits { MaxTotalDecodedBytes = 100 }[PdfLimitKind.MaxTotalDecodedBytes];

        guard.Charge(total, 60);
        guard.Charge(total, 40);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Charge(total, 1));
        Assert.AreEqual("PdfImportLimits.MaxTotalDecodedBytes", exception.LimitId.Name);
    }
}
