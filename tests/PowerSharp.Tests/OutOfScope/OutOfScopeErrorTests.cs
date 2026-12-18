// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.OutOfScope;

/// <summary>
/// Tests of the operation and tool errors for out-of-scope requests (T37.01.04, FR-CMP-090, FR-CMP-091, FR-CMP-011): <c>PSA3701</c> and
/// <c>PSA3702</c> with the register's alternatives in <c>expected</c> and <c>hint</c>. The expected texts are the wording of spec 37 section 3.4
/// and of the register file, written out here, not read from the generated table.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-090")]
[Requirement("FR-CMP-091")]
[Requirement("FR-CMP-011")]
public sealed class OutOfScopeErrorTests
{
    private const string SwfHint = "Alternatives: HTML5 export with animations and transitions; animated GIF and frame sequences; PDF.";

    private const string SwfMessage = "Requested format or feature is out of scope. SWF export is out of scope: Flash Player reached end of life on 31 December 2020 and browsers removed it; no current consumer plays SWF.";

    private static readonly string[] s_swfAlternatives = ["html5", "gif", "pdf"];

    private static readonly string[] s_mapAlternatives = ["cached-geography", "caller-supplied-geometry"];

    private static readonly string[] s_ppt95Alternatives = ["ppt97", "pptx"];

    // ---- the registry entries ----

    [TestMethod]
    public void Codes_AreRegisteredWithMessagesAndHints()
    {
        CodeInfo format = PsaCodes.Get("PSA3701");
        CodeInfo map = PsaCodes.Get("PSA3702");

        Assert.AreEqual("PSA3701", OutOfScopeErrors.OutOfScopeCode);
        Assert.AreEqual("PSA3702", OutOfScopeErrors.MapChartGeodataCode);
        Assert.AreEqual("Requested format or feature is out of scope.", format.MessageTemplate);
        Assert.AreEqual("Map-chart change needs geodata PowerSharp cannot obtain.", map.MessageTemplate);
        Assert.IsGreaterThan(0, format.Remediation.Length);
        Assert.IsGreaterThan(0, map.Remediation.Length);
    }

    // ---- operations: TryReport ----

    [TestMethod]
    public void TryReport_Swf_ReportsPsa3701WithTheRegisterAlternatives()
    {
        var context = new ValidationContext(Presentation.Create(), 3);

        bool reported = OutOfScopeErrors.TryReport(context, "swf", "/format", "slide:257");

        Assert.IsTrue(reported);
        Assert.AreEqual(1, context.Errors.Count);
        ValidationError error = context.Errors[0];
        Assert.AreEqual("PSA3701", error.Code);
        Assert.AreEqual(3, error.OperationIndex);
        Assert.AreEqual("/ops/3/format", error.JsonPointer);
        Assert.AreEqual(SwfMessage, error.Message);
        Assert.AreEqual("slide:257", error.Target);
        CollectionAssert.AreEqual(s_swfAlternatives, error.Expected.ToArray());
        Assert.AreEqual("swf", error.Found);
        Assert.AreEqual(SwfHint, error.Hint);
    }

    [TestMethod]
    [DataRow("SWF")]
    [DataRow("Swf")]
    public void TryReport_KeyInAnyCase_IsMatchedAndFoundKeepsTheRequestText(string key)
    {
        var context = new ValidationContext(Presentation.Create(), 0);

        Assert.IsTrue(OutOfScopeErrors.TryReport(context, key, "/format"));

        Assert.AreEqual("PSA3701", context.Errors[0].Code);
        Assert.AreEqual(key, context.Errors[0].Found);
        Assert.IsNull(context.Errors[0].Target);
    }

    [TestMethod]
    public void TryReport_MapChartGeodata_ReportsPsa3702WithCallerSuppliedGeometry()
    {
        var context = new ValidationContext(Presentation.Create(), 1);

        Assert.IsTrue(OutOfScopeErrors.TryReport(context, "map-chart-geodata", "/regions"));

        ValidationError error = context.Errors[0];
        Assert.AreEqual("PSA3702", error.Code);
        Assert.AreEqual("/ops/1/regions", error.JsonPointer);
        Assert.AreEqual(
            "Map-chart change needs geodata PowerSharp cannot obtain. Live map geodata is out of scope: Creating or re-gridding map charts needs boundary data from an online service that PowerSharp cannot call or license.",
            error.Message);
        CollectionAssert.AreEqual(s_mapAlternatives, error.Expected.ToArray());
        Assert.AreEqual(
            "Alternatives: Map charts load, save and render from their cached geography; New regions need caller-supplied geometry.",
            error.Hint);
    }

    [TestMethod]
    public void TryReport_PowerPoint95_IsPsa3701BecauseTheRegisterNamesNoCodeForIt()
    {
        var context = new ValidationContext(Presentation.Create(), 0);

        Assert.IsTrue(OutOfScopeErrors.TryReport(context, "ppt95", "/format"));

        ValidationError error = context.Errors[0];
        Assert.AreEqual("PSA3701", error.Code);
        CollectionAssert.AreEqual(s_ppt95Alternatives, error.Expected.ToArray());
        Assert.AreEqual("Alternatives: PPT 97\u20132003; PPTX.", error.Hint);
        StringAssert.StartsWith(error.Message, "Requested format or feature is out of scope. PowerPoint 95 write is out of scope: ");
    }

    [TestMethod]
    [DataRow("pdf")]
    [DataRow("pptx")]
    [DataRow("")]
    [DataRow(null)]
    [DataRow(".swf")]
    public void TryReport_RequestOutsideTheRegister_ReportsNothing(string? key)
    {
        var context = new ValidationContext(Presentation.Create(), 0);

        Assert.IsFalse(OutOfScopeErrors.TryReport(context, key, "/format"));

        Assert.IsFalse(context.HasErrors);
    }

    [TestMethod]
    public void TryReport_BadArguments_Throw()
    {
        var context = new ValidationContext(Presentation.Create(), 0);

        Assert.ThrowsExactly<ArgumentNullException>(() => OutOfScopeErrors.TryReport(null!, "swf", "/format"));
        Assert.ThrowsExactly<ArgumentNullException>(() => OutOfScopeErrors.TryReport(context, "swf", null!));
        Assert.ThrowsExactly<ArgumentException>(() => OutOfScopeErrors.TryReport(context, "swf", "format"));
    }

    // ---- tools: TryCreate ----

    [TestMethod]
    public void TryCreate_Swf_MakesTheOpErrorOfATool()
    {
        Assert.IsTrue(OutOfScopeErrors.TryCreate("swf", "/format", out OpError? error));
        Assert.AreEqual("PSA3701", error.Code);
        Assert.IsNull(error.OperationIndex);
        Assert.IsNull(error.OperationId);
        Assert.AreEqual("/format", error.JsonPointer);
        Assert.AreEqual(SwfMessage, error.Message);
        Assert.IsNull(error.Target);
        CollectionAssert.AreEqual(s_swfAlternatives, error.Expected.ToArray());
        Assert.AreEqual("swf", error.Found);
        Assert.AreEqual(SwfHint, error.Hint);
        Assert.AreEqual("PSA3701 at /format: " + SwfMessage, error.ToString());
    }

    [TestMethod]
    public void TryCreate_OperationOfABatch_CarriesItsIndexIdAndTarget()
    {
        Assert.IsTrue(OutOfScopeErrors.TryCreate("map-chart-geodata", "/ops/2/regions", out OpError? error, 2, "regions", "slide:257/shape:4"));
        Assert.AreEqual("PSA3702", error.Code);
        Assert.AreEqual(2, error.OperationIndex);
        Assert.AreEqual("regions", error.OperationId);
        Assert.AreEqual("slide:257/shape:4", error.Target);
        CollectionAssert.AreEqual(s_mapAlternatives, error.Expected.ToArray());
    }

    [TestMethod]
    public void TryCreate_RequestOutsideTheRegister_ReturnsFalse()
    {
        Assert.IsFalse(OutOfScopeErrors.TryCreate("pdf", "/format", out OpError? error));
        Assert.IsNull(error);
        Assert.IsFalse(OutOfScopeErrors.TryCreate(null, "/format", out error));
        Assert.IsNull(error);
    }

    [TestMethod]
    public void TryCreate_BadArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OutOfScopeErrors.TryCreate("swf", null!, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OutOfScopeErrors.TryCreate("swf", "/format", out _, -1));
    }

    // ---- lookups ----

    [TestMethod]
    public void IsOutOfScope_AnswersFromTheRegister()
    {
        Assert.IsTrue(OutOfScopeErrors.IsOutOfScope("swf"));
        Assert.IsTrue(OutOfScopeErrors.IsOutOfScope("PPT95"));
        Assert.IsTrue(OutOfScopeErrors.IsOutOfScope("map-chart-geodata"));
        Assert.IsFalse(OutOfScopeErrors.IsOutOfScope("html5"));
        Assert.IsFalse(OutOfScopeErrors.IsOutOfScope(null));
    }

    [TestMethod]
    public void AlternativeIds_AreTheRegisterIdsInOrder()
    {
        CollectionAssert.AreEqual(s_swfAlternatives, OutOfScopeErrors.AlternativeIds("swf").ToArray());
        CollectionAssert.AreEqual(s_ppt95Alternatives, OutOfScopeErrors.AlternativeIds("ppt95").ToArray());
        Assert.AreEqual(0, OutOfScopeErrors.AlternativeIds("pdf").Count);
        Assert.AreEqual(0, OutOfScopeErrors.AlternativeIds(null).Count);
    }
}
