// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.Tests.Surfaces;

/// <summary>The surfaces that only tell something (T41.11.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-300")]
[Requirement("FR-AGT-303")]
[Requirement("FR-AGT-304")]
public sealed class ReportSurfaceTests
{
    public static IEnumerable<object[]> Reports => SurfaceSamples.Reports.Select(kind => new object[] { kind });

    [TestMethod]
    [DynamicData(nameof(Reports))]
    public void Report_HasItsGoldenSurface_AndNothingToPress(string kind)
    {
        A2uiSurface surface = SurfaceSamples.Report(kind);
        Snapshot.Match(InteractionSurfaceTests.ToGolden(surface), kind);
        Assert.IsNull(surface.InteractionId);
        Assert.IsNotEmpty(surface.PlainText);
        Assert.IsFalse(SurfaceSamples.ComponentsOf(surface).Values.Any(component => component.TryGetProperty("action", out _)));
        Assert.DoesNotContain("http", surface.Messages[0].GetProperty("createSurface").GetProperty("components").GetRawText());
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("""{"slides":{}}""")]
    [DataRow("""{"title":4,"slides":[null,1,{"title":[],"kind":{},"bullets":3}]}""")]
    public void OutlineOfAnotherShape_IsShownAsFarAsItGoes(string outline)
    {
        A2uiSchema.AssertSurface(A2uiSurface.OfOutline("call-1", JsonElement.Parse(outline)).Messages);
    }

    [TestMethod]
    public void LongOutline_IsCut()
    {
        string outline = """{"slides":[""" + string.Join(',', Enumerable.Repeat("{}", 150)) + "]}";
        Assert.EndsWith("- 50 more slides", A2uiSurface.OfOutline("call-1", JsonElement.Parse(outline)).PlainText);
    }
}
