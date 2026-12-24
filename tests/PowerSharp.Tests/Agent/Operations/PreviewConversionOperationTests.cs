// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of previewConversion (T22.25.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-501")]
public sealed class PreviewConversionOperationTests
{
    [TestMethod]
    [DataRow("ppt", DocumentFormat.Ppt)]
    [DataRow("pps", DocumentFormat.Pps)]
    [DataRow("pot", DocumentFormat.Pot)]
    [DataRow("odp", DocumentFormat.Odp)]
    [DataRow("fodp", DocumentFormat.Fodp)]
    public void Apply_ReturnsTheReportOfTheTypedPreview_AndChangesNothing(string name, DocumentFormat format)
    {
        using Presentation deck = Deck();
        long version = deck.Version;
        int images = deck.Images.Count;

        ApplyResult result = deck.Apply([new PreviewConversionOperation { Format = name }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join('\n', result.Errors));
        Assert.AreEqual(version, result.VersionBefore);
        Assert.AreEqual(version, result.VersionAfter);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(images, deck.Images.Count);
        Assert.IsEmpty(result.Operations[0].Changed);
        var report = ConversionReport.FromJson(result.Operations[0].Data!.Value.GetRawText());
        Assert.AreEqual(PptConversion.Preview(deck, format).ToJson(), report.ToJson());
        Assert.AreEqual(format, report.TargetFormat);
    }

    [TestMethod]
    public void Apply_GivesTheLossesWithRefs()
    {
        using Presentation deck = Deck();

        ApplyResult result = deck.Apply([new PreviewConversionOperation { Format = "ppt" }]);

        var report = ConversionReport.FromJson(result.Operations[0].Data!.Value.GetRawText());
        ConversionLoss loss = report.Losses.Single(static loss => loss.Code == "PS2245");
        Assert.AreEqual(ElementRef.Of(deck.Slides[0].Shapes.Shapes[^1]).ToString(), loss.Target?.ToString());
    }

    [TestMethod]
    public void DryRun_ReturnsTheReportToo()
    {
        using Presentation deck = Deck();
        PreviewConversionOperation[] operations = [new() { Format = "ppt" }];

        ApplyResult dry = deck.Apply(operations, ApplyOptions.Default with { DryRun = true });

        Assert.IsTrue(dry.IsDryRun);
        Assert.IsEmpty(dry.Errors);
        Assert.AreEqual(deck.Apply(operations).Operations[0].Data!.Value.GetRawText(), dry.Operations[0].Data!.Value.GetRawText());
    }

    [TestMethod]
    public void Options_ReachThePreview()
    {
        using Presentation deck = Deck();
        PreviewConversionOptions options = Read<PreviewConversionOperation>(
            """{ "op": "previewConversion", "format": "ppt", "options": { "rootStorageClassId": "00000000-0000-0000-0000-000000000000", "writeRoundTripRecords": false, "embedFonts": true, "lossPolicy": "dropAndReport" } }""").Options!;

        ApplyResult result = deck.Apply([new PreviewConversionOperation { Format = "ppt", Options = options }]);

        var expected = new PptSaveOptions { RootStorageClassId = Guid.Empty, WriteRoundTripRecords = false, EmbedFonts = true, LossPolicy = ConversionLossPolicy.DropAndReport };
        Assert.AreEqual(expected, PreviewConversionOperations.ToOptions(options));
        Assert.AreEqual(PptConversion.Preview(deck, DocumentFormat.Ppt, expected).ToJson(), ConversionReport.FromJson(result.Operations[0].Data!.Value.GetRawText()).ToJson());
        Assert.AreEqual(new PptSaveOptions(), PreviewConversionOperations.ToOptions(new PreviewConversionOptions()));
    }

    [TestMethod]
    [DataRow("pptx", null, null, "PSA2201", "/ops/0/format")]
    [DataRow("PPT", null, null, "PSA2201", "/ops/0/format")]
    [DataRow("ppt", "ignore", null, "PSA2202", "/ops/0/options/lossPolicy")]
    [DataRow("ppt", null, "no-guid", "PSA2202", "/ops/0/options/rootStorageClassId")]
    [DataRow("odp", "ignore", null, "PSA2301", "/ops/0/options/lossPolicy")]
    [DataRow("odp", null, "64818d10-4f9b-11cf-86ea-00aa00b929e8", "PSA2301", "/ops/0/options/rootStorageClassId")]
    [Requirement("FR-PPT-502")]
    public void AWrongValue_IsRefused(string format, string? policy, string? classId, string code, string place)
    {
        using Presentation deck = Deck();
        long version = deck.Version;
        PreviewConversionOptions? options = policy is null && classId is null ? null : new PreviewConversionOptions { LossPolicy = policy, RootStorageClassId = classId };

        ApplyResult result = deck.Apply([new PreviewConversionOperation { Format = format, Options = options }]);

        OpError error = result.Errors.Single();
        Assert.AreEqual(code, error.Code);
        Assert.AreEqual(place, error.JsonPointer);
        Assert.IsNotEmpty(error.Expected);
        Assert.IsNotNull(error.Found);
        Assert.AreEqual(version, deck.Version);
    }

    private static T Read<T>(string json)
        where T : DeckOperation
    {
        OperationDescriptor descriptor = OperationRegistry.Core.Operations.Single(static operation => operation.Name == "previewConversion");
        Assert.IsTrue(descriptor.IsReadOnly);
        using var document = JsonDocument.Parse(json);
        return (T)document.RootElement.Deserialize(descriptor.JsonTypeInfo)!;
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(
            ChartType.ClusteredColumn, new Rect2D(Length.Zero, Length.Zero, Length.FromCentimeters(8), Length.FromCentimeters(5)));
        return presentation;
    }
}
