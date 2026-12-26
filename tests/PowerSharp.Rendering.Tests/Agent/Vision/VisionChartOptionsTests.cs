// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Export.Requests;
using PowerSharp.Rendering.Raster.Contracts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>The object <c>charts</c> of vision renders and export requests (T17.33.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-205")]
[Requirement("FR-CHR-207")]
[Requirement("FR-CHR-196")]
public sealed class VisionChartOptionsTests
{
    private const string Full = """{"charts":{"colorVisionSafe":true,"resolveLabelCollisions":true,"dataTable":"always"}}""";

    [TestMethod]
    public void Json_BecomesTheOptionsOfTheRenderer()
    {
        ChartRenderOptions charts = VisionRenderOptions.FromJson(Full).Render.Charts;

        Assert.IsTrue(charts.ColorVisionSafe);
        Assert.IsTrue(charts.ResolveLabelCollisions);
        Assert.AreEqual(HiddenDataTableMode.Always, charts.Accessibility.DataTable);
        Assert.AreEqual(ChartAccessibilityOptions.Default with { DataTable = HiddenDataTableMode.Always }, charts.Accessibility);
        Assert.AreEqual(Full, VisionRenderOptions.FromJson(Full).ToJson());
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{"charts":{}}""")]
    [DataRow("""{"charts":null}""")]
    [DataRow("""{"charts":{"colorVisionSafe":false,"dataTable":"auto"}}""")]
    public void WhatIsMissing_KeepsItsDefault(string json)
    {
        var options = VisionRenderOptions.FromJson(json);

        Assert.AreEqual(ChartRenderOptions.Default, options.Render.Charts);
        Assert.AreEqual("{}", options.ToJson());
    }

    [TestMethod]
    public void TheOtherOptionsOfTheRender_Stay()
    {
        var options = VisionRenderOptions.FromJson("""{"charts":{"colorVisionSafe":true},"render":{"colorMode":"grayscale"}}""");

        Assert.AreEqual(OutputColorMode.Grayscale, options.Render.ColorMode);
        Assert.IsTrue(options.Render.Charts.ColorVisionSafe);
        Assert.IsFalse(options.Render.Charts.ResolveLabelCollisions);
    }

    [TestMethod]
    [DataRow("""{"charts":{"patterns":true}}""")]
    [DataRow("""{"charts":{"colorVisionSafe":"yes"}}""")]
    [DataRow("""{"charts":{"dataTable":"sometimes"}}""")]
    [DataRow("""{"charts":{"dataTable":2}}""")]
    [DataRow("""{"charts":true}""")]
    public void WrongMember_IsRefused(string json)
    {
        _ = Assert.ThrowsExactly<JsonException>(() => VisionRenderOptions.FromJson(json));

        string request = "{\"format\":\"pdf\"," + json[1..];
        Assert.IsFalse(ExportRequestJson.TryRead(JsonElement.Parse(request), ExportJsonContext.Default.ExportRequest, string.Empty, out _, out OpError? error));
        Assert.AreEqual(PsaCodes.SchemaViolation, error.Code);
        Assert.StartsWith("/charts", error.JsonPointer);
    }

    [TestMethod]
    public void Undefined_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VisionChartOptions { DataTable = (HiddenDataTableMode)9 }.ToOptions());
    }

    // The picture of the JSON is the one of the same options in code, and another one than without them.
    [TestMethod]
    [DataRow("colorVisionSafe")]
    [DataRow("resolveLabelCollisions")]
    public void Options_ReachTheDrawingOfTheChart(string member)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 8);
        foreach (ChartSeries series in chart.Series)
        {
            // Labels at the base of narrow columns cover each other.
            DataLabelSettings labels = series.GetOrCreateDataLabels();
            labels.ShowValue = true;
            labels.ShowSeriesName = true;
        }

        var options = VisionRenderOptions.FromJson("{\"maxLongEdge\":600,\"charts\":{\"" + member + "\":true}}");
        var expected = new ChartRenderOptions { ColorVisionSafe = member == "colorVisionSafe", ResolveLabelCollisions = member != "colorVisionSafe" };

        byte[] picture = Render(deck, options);

        CollectionAssert.AreEqual(Render(deck, new VisionRenderOptions { MaxLongEdge = 600, Render = new RenderOptions { Charts = expected } }), picture);
        CollectionAssert.AreNotEqual(Render(deck, new VisionRenderOptions { MaxLongEdge = 600 }), picture);
    }

    [TestMethod]
    [Requirement("FR-CHR-197")]
    public void DataTable_IsNotDrawn()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns(series: 2);

        CollectionAssert.AreEqual(Render(deck, new VisionRenderOptions()), Render(deck, VisionRenderOptions.FromJson("""{"charts":{"dataTable":"always"}}""")));
    }

    [TestMethod]
    public void ExportRequest_HasTheSameObject()
    {
        const string Json = """{"format":"pdf","charts":{"colorVisionSafe":true,"dataTable":"off"}}""";
        Assert.IsTrue(ExportRequestJson.TryRead(JsonElement.Parse(Json), ExportJsonContext.Default.ExportRequest, string.Empty, out ExportRequest? request, out _));

        Assert.AreEqual(Json, JsonSerializer.Serialize(request, ExportJsonContext.Default.ExportRequest));
        ChartRenderOptions charts = request.Charts!.ToOptions();
        Assert.IsTrue(charts.ColorVisionSafe);
        Assert.AreEqual(HiddenDataTableMode.Off, charts.Accessibility.DataTable);
    }

    [TestMethod]
    public void Schemas_ListTheThreeMembers()
    {
        foreach (JsonNode schema in new[] { RasterJsonContext.Default.VisionOptionsContract.GetJsonSchemaAsNode(), ExportJsonContext.Default.ExportRequest.GetJsonSchemaAsNode() })
        {
            JsonObject members = schema["properties"]!["charts"]!["properties"]!.AsObject();

            Assert.AreEqual("colorVisionSafe resolveLabelCollisions dataTable", string.Join(' ', members.Select(static member => member.Key)));
            Assert.AreEqual("off auto always", string.Join(' ', members["dataTable"]!["enum"]!.AsArray().Where(static value => value is not null).Select(static value => value!.GetValue<string>())));
        }

        Assert.AreEqual("colorVisionSafe resolveLabelCollisions dataTable", string.Join(' ', VisionChartOptions.GetSchemaConstraints().Select(static constraint => constraint.Property)));
    }

    private static byte[] Render(ChartTestDeck deck, VisionRenderOptions options)
    {
        return VisionRenderer.Render(deck.Slide, options with { Marks = false }, deck.Fonts, default).Data.ToArray();
    }
}
