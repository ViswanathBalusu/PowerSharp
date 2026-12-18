// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts;

/// <summary>Tests of <see cref="ChartException"/> and <see cref="ChartCombinationException"/> (spec 16 section 8.2, IR-CHM-004, FR-CHM-240).</summary>
[TestClass]
public sealed class ChartExceptionTests
{
    private static readonly DiagnosticCode s_code = DiagnosticCode.Parse("PS1602");

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void TheTypes_DeriveFromPowerSharpException()
    {
        Assert.IsTrue(typeof(PowerSharpException).IsAssignableFrom(typeof(ChartException)));
        Assert.AreSame(typeof(PowerSharpException), typeof(ChartException).BaseType);
        Assert.AreSame(typeof(ChartException), typeof(ChartCombinationException).BaseType);
        Assert.IsTrue(typeof(ChartCombinationException).IsSealed);
        Assert.IsFalse(typeof(ChartException).IsSealed);
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void ChartException_CarriesTheCodeTheMessageAndTheElement()
    {
        var location = new DiagnosticLocation(PartName: "/ppt/charts/chart1.xml", XmlPath: "/c:chartSpace");
        var inner = new InvalidOperationException("inner");

        var exception = new ChartException(s_code, "The value is wrong.", "/c:chartSpace/c:chart", location, inner);

        Assert.AreEqual(s_code, exception.Code);
        Assert.AreEqual("/c:chartSpace/c:chart", exception.ElementReference);
        Assert.AreSame(location, exception.Location);
        Assert.AreSame(inner, exception.InnerException);
        Assert.AreEqual("The value is wrong. (element /c:chartSpace/c:chart)", exception.Message);
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void ChartException_WithoutAnElement_KeepsTheMessageAsIs()
    {
        var exception = new ChartException(s_code, "The value is wrong.");

        Assert.IsNull(exception.ElementReference);
        Assert.IsNull(exception.Location);
        Assert.IsNull(exception.InnerException);
        Assert.AreEqual("The value is wrong.", exception.Message);
        Assert.AreEqual("The value is wrong.", new ChartException(s_code, "The value is wrong.", string.Empty).Message);
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void ChartException_SanitizesTheElementInTheMessageButKeepsItOnTheProperty()
    {
        string element = "/c:chartSpace/c:ser[@name='" + new string('x', 200) + "\n']";

        var exception = new ChartException(s_code, "The value is wrong.", element);

        Assert.AreEqual(element, exception.ElementReference);
        Assert.IsFalse(exception.Message.Contains('\n', StringComparison.Ordinal));
        Assert.IsLessThan(200, exception.Message.Length);
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void ChartException_RejectsADefaultCodeAndANullMessage()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ChartException(default, "x"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ChartException(s_code, null!));
    }

    [TestMethod]
    [Requirement("FR-CHM-240")]
    [Requirement("IR-CHM-004")]
    public void CombinationException_CarriesTheRuleTheRequestedTypeAndTheConflictingKind()
    {
        var exception = new ChartCombinationException(ChartCombinationRule.Mixed2DAnd3D, ChartType.Pie3D, ChartGroupKind.Bar, "/c:chartSpace/c:chart/c:plotArea");

        Assert.AreEqual(ChartCombinationRule.Mixed2DAnd3D, exception.Rule);
        Assert.AreEqual(ChartType.Pie3D, exception.Requested);
        Assert.AreEqual(ChartGroupKind.Bar, exception.Conflicting);
        Assert.AreEqual("/c:chartSpace/c:chart/c:plotArea", exception.ElementReference);
        Assert.IsInstanceOfType<ChartException>(exception);
        Assert.IsInstanceOfType<PowerSharpException>(exception);
        Assert.IsTrue(exception.Message.Contains("Pie3D", StringComparison.Ordinal));
        Assert.IsTrue(exception.Message.Contains("Mixed2DAnd3D", StringComparison.Ordinal));
        Assert.IsTrue(exception.Message.Contains("conflicting group Bar", StringComparison.Ordinal));
        Assert.IsFalse(exception.Message.Contains('\n', StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-CHM-240")]
    public void CombinationException_WithoutAConflictingKind_HasNullConflictingAndNoGroupInTheMessage()
    {
        var exception = new ChartCombinationException(ChartCombinationRule.TooManyAxisGroups, ChartType.ClusteredColumn);

        Assert.IsNull(exception.Conflicting);
        Assert.IsNull(exception.ElementReference);
        Assert.IsFalse(exception.Message.Contains("conflicting group", StringComparison.Ordinal));
        Assert.IsTrue(exception.Message.EndsWith('.'));
    }

    [TestMethod]
    [Requirement("FR-CHM-240")]
    public void CombinationException_EveryRule_NamesItselfInTheMessage()
    {
        foreach (ChartCombinationRule rule in Enum.GetValues<ChartCombinationRule>())
        {
            var exception = new ChartCombinationException(rule, ChartType.Line);

            Assert.AreEqual(rule, exception.Rule);
            Assert.IsTrue(exception.Message.Contains(rule.ToString(), StringComparison.Ordinal), rule.ToString());
        }

        // The five rules of section 8.2, in the order the spec lists them.
        string[] expectedRules = ["Mixed2DAnd3D", "AxesNotCombinable", "TypeNotCombinable", "TooManyAxisGroups", "ExtendedNotCombinable"];
        CollectionAssert.AreEqual(expectedRules, Enum.GetNames<ChartCombinationRule>());
    }

    [TestMethod]
    [Requirement("IR-CHM-004")]
    public void CombinationException_CarriesTheRegisteredCodeOfTheAgentOperationError()
    {
        var exception = new ChartCombinationException(ChartCombinationRule.AxesNotCombinable, ChartType.Radar, ChartGroupKind.Pie);

        Assert.AreEqual("PSA1603", exception.Code.Value);
        Assert.IsTrue(CodeCatalog.TryGet(exception.Code, out CodeInfo? info));
        Assert.AreEqual("CombinationNotAllowed", info.Name);
        Assert.AreEqual(DiagnosticCodeKind.OperationError, info.Kind);
        Assert.AreEqual(16, info.Chapter);
        Assert.AreEqual(1, CodeCatalog.All.Count(c => c.Code == exception.Code));
    }

    [TestMethod]
    [Requirement("FR-CHM-240")]
    public void CombinationException_WithAValueOutsideAnEnumeration_Throws()
    {
        ArgumentOutOfRangeException rule = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ChartCombinationException((ChartCombinationRule)99, ChartType.Pie));
        ArgumentOutOfRangeException requested = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ChartCombinationException(ChartCombinationRule.Mixed2DAnd3D, (ChartType)999));
        ArgumentOutOfRangeException conflicting = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ChartCombinationException(ChartCombinationRule.Mixed2DAnd3D, ChartType.Pie, (ChartGroupKind)99));

        Assert.AreEqual("rule", rule.ParamName);
        Assert.AreEqual("requested", requested.ParamName);
        Assert.AreEqual("conflicting", conflicting.ParamName);
    }

    [TestMethod]
    [Requirement("FR-CHM-240")]
    public void ChartType_HasThe81PresetsOfSection64ThenCombinationAndUnknown()
    {
        ChartType[] all = [.. Enum.GetValues<ChartType>()];

        Assert.HasCount(83, all);
        Assert.AreEqual(ChartType.ClusteredColumn, all[0]);
        Assert.AreEqual(ChartType.RegionMap, all[80]);
        Assert.AreEqual(ChartType.Combination, all[81]);
        Assert.AreEqual(ChartType.Unknown, all[82]);
        Assert.AreEqual(83, all.Distinct().Count());
        Assert.IsFalse(Enum.GetNames<ChartType>().Any(static name => name.Contains("PercentsStacked", StringComparison.Ordinal)));
        Assert.AreEqual(14, Enum.GetNames<ChartType>().Count(static name => name.StartsWith("PercentStacked", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-CHM-240")]
    public void ChartGroupKind_HasTheSeventeenKindsOfSection34InOrder()
    {
        string[] expected =
        [
            "Bar", "Bar3D", "Line", "Line3D", "Area", "Area3D", "Pie", "Pie3D", "Doughnut", "OfPie",
            "Radar", "Scatter", "Stock", "Surface", "Surface3D", "Bubble", "Extended",
        ];
        CollectionAssert.AreEqual(expected, Enum.GetNames<ChartGroupKind>());
    }
}
