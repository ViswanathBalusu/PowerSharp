// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Api;

/// <summary>
/// Tests of <see cref="HtmlImportLimits"/> (T31.01.04, FR-IMP-500): the defaults and the behaviour on excess of the table in spec 31 section 8.2, the
/// validation of the record, and that the rules it hands out make a <see cref="LimitGuard"/> throw or truncate as the table says.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-500")]
public sealed class HtmlImportLimitsTests
{
    private const long Mi = 1024 * 1024;

    // Spec 31 section 8.2 in order: kind, default, action on excess, the code that reports a reduction (null: none).
    private static readonly (HtmlLimitKind Kind, long Default, LimitAction Action, string? Code)[] s_table =
    [
        (HtmlLimitKind.MaxInputChars, 16_777_216, LimitAction.Fail, null),
        (HtmlLimitKind.MaxNestingDepth, 256, LimitAction.Clamp, "PS3137"),
        (HtmlLimitKind.MaxAttributesPerElement, 1_024, LimitAction.Clamp, "PS3137"),
        (HtmlLimitKind.MaxParagraphs, 100_000, LimitAction.Fail, null),
        (HtmlLimitKind.MaxSlides, 1_000, LimitAction.Fail, null),
        (HtmlLimitKind.MaxStyleBytes, 4 * Mi, LimitAction.Clamp, "PS3131"),
        (HtmlLimitKind.MaxResourceBytes, 32 * Mi, LimitAction.Clamp, "PS3135"),
        (HtmlLimitKind.MaxResourceCount, 256, LimitAction.Clamp, "PS3135"),
    ];

    private static readonly string[] s_structureCodes = ["PS3137", "PS3137"];

    [TestMethod]
    public void Table_ListsEveryLimitOnce()
    {
        HtmlLimitKind[] kinds = Enum.GetValues<HtmlLimitKind>();

        Assert.HasCount(kinds.Length, s_table);
        CollectionAssert.AreEquivalent(kinds, s_table.Select(static row => row.Kind).ToArray());
    }

    [TestMethod]
    public void Default_CarriesTheValuesOfSpecSection82()
    {
        foreach ((HtmlLimitKind kind, long value, _, _) in s_table)
        {
            Assert.AreEqual(value, HtmlImportLimits.Default[kind].Value, kind.ToString());
        }

        Assert.AreEqual(new HtmlImportLimits(), HtmlImportLimits.Default);
        Assert.AreEqual(16_777_216, HtmlImportLimits.Default.MaxInputChars);
        Assert.AreEqual(1_000, HtmlImportLimits.Default.MaxSlides);
    }

    [TestMethod]
    public void Rule_NamesTheLimitAndStatesTheActionAndTheCodeOfSpecSection82()
    {
        foreach ((HtmlLimitKind kind, _, LimitAction action, string? code) in s_table)
        {
            ImportLimit rule = HtmlImportLimits.Default[kind];

            Assert.AreEqual("HtmlImportLimits." + kind, rule.Id.Name);
            Assert.AreEqual(action, rule.OnExcess, kind.ToString());
            Assert.AreEqual(code, rule.Report.IsDefault ? null : rule.Report.Value, kind.ToString());
        }
    }

    [TestMethod]
    public void Setters_RejectValuesBelowTheSmallestMeaningfulOne()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new HtmlImportLimits { MaxInputChars = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new HtmlImportLimits { MaxNestingDepth = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new HtmlImportLimits { MaxAttributesPerElement = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new HtmlImportLimits { MaxSlides = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = HtmlImportLimits.Default with { MaxResourceCount = -1 });
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new HtmlImportLimits { MaxParagraphs = 0 });
        Assert.AreEqual("MaxParagraphs", exception.ParamName);
    }

    [TestMethod]
    public void Setters_AcceptZeroForTheLimitsThatMayForbidTheirThing()
    {
        var limits = new HtmlImportLimits { MaxResourceCount = 0, MaxResourceBytes = 0, MaxStyleBytes = 0, MaxAttributesPerElement = 0 };

        Assert.AreEqual(0, limits[HtmlLimitKind.MaxResourceCount].Value);
        Assert.AreEqual(0, limits[HtmlLimitKind.MaxStyleBytes].Value);
    }

    [TestMethod]
    public void Rule_UnknownKind_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = HtmlImportLimits.Default[(HtmlLimitKind)99]);
    }

    [TestMethod]
    public void Guard_LimitThatThrows_ThrowsAnExceptionThatNamesTheLimit()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var limits = new HtmlImportLimits { MaxInputChars = 100 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => guard.Check(limits[HtmlLimitKind.MaxInputChars], 101));

        Assert.AreEqual("HtmlImportLimits.MaxInputChars", exception.LimitId.Name);
        Assert.AreEqual(100, exception.ConfiguredValue);
        Assert.AreEqual(101, exception.ObservedValue);
    }

    [TestMethod]
    public void Guard_NestingAndAttributeLimits_ReportPS3137AndGoOn()
    {
        var sink = new CollectingDiagnosticsSink();
        var guard = new LimitGuard(new DiagnosticsReporter(sink), CancellationToken.None);
        var limits = new HtmlImportLimits { MaxNestingDepth = 4, MaxAttributesPerElement = 2 };

        Assert.AreEqual(LimitDecision.WithinLimit, guard.Check(limits[HtmlLimitKind.MaxNestingDepth], 4));
        Assert.AreEqual(LimitDecision.Clamp, guard.Check(limits[HtmlLimitKind.MaxNestingDepth], 5));
        Assert.AreEqual(LimitDecision.Clamp, guard.Check(limits[HtmlLimitKind.MaxAttributesPerElement], 3));

        CollectionAssert.AreEqual(s_structureCodes, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void Guard_ResourceCount_IsChargedAcrossTheResourcesOfOneImport()
    {
        var sink = new CollectingDiagnosticsSink();
        var guard = new LimitGuard(new DiagnosticsReporter(sink), CancellationToken.None);
        ImportLimit count = new HtmlImportLimits { MaxResourceCount = 2 }[HtmlLimitKind.MaxResourceCount];

        Assert.AreEqual(1, guard.Charge(count, 1));
        Assert.AreEqual(1, guard.Charge(count, 1));
        Assert.AreEqual(0, guard.Charge(count, 1));

        Assert.AreEqual("PS3135", sink.Diagnostics.Single().Code.Value);
    }
}
