// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Snapshot;

/// <summary>The service that makes pictures of charts and its requests (T17.23.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-160")]
[Requirement("IR-CHR-004")]
public sealed class ChartSnapshotServiceTests
{
    [TestMethod]
    public void TheServicesOfThisPackage_HaveIt()
    {
        using var deck = new ChartTestDeck();

        Assert.IsInstanceOfType<ChartSnapshotService>(RenderingLayoutServices.Default.ChartSnapshot);
        Assert.IsInstanceOfType<ChartSnapshotService>(RenderingLayoutServices.Create(deck.Fonts).ChartSnapshot);
    }

    [TestMethod]
    public void Request_HasTheDefaultsOfTheSpecAndChecksItsValues()
    {
        var request = new ChartSnapshotRequest();

        Assert.AreEqual((ChartSnapshotFormat.Png, 192.0, false), (request.Format, request.Dpi, request.TransparentBackground));
        Assert.IsNull(request.Fonts);
        Assert.AreEqual("Dpi", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ChartSnapshotRequest(Dpi: 0)).ParamName);
        Assert.AreEqual("Dpi", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => request with { Dpi = double.NaN }).ParamName);
        Assert.AreEqual("Format", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ChartSnapshotRequest((ChartSnapshotFormat)3)).ParamName);
        Assert.AreEqual("Limits", Assert.ThrowsExactly<ArgumentNullException>(() => request with { Limits = null! }).ParamName);
    }

    [TestMethod]
    public void RenderPicture_IsThePngOfTheResolution()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        var service = new ChartSnapshotService(deck.Fonts);

        ReadOnlyMemory<byte> picture = ((IChartSnapshotService)service).RenderPicture(chart.Frame, 96, CancellationToken.None);

        CollectionAssert.AreEqual(service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 96, TransparentBackground: true)).Bytes.ToArray(), picture.ToArray());
    }

    [TestMethod]
    public void RenderPicture_ChartThatCannotBeDrawn_IsEmpty()
    {
        using var deck = new ChartTestDeck();
        IChartSnapshotService service = new ChartSnapshotService(deck.Fonts);

        Assert.IsTrue(service.RenderPicture(deck.AddChart().Frame, 96, CancellationToken.None).IsEmpty, "A chart without a group.");
        Assert.IsTrue(service.RenderPicture(deck.AddColumns(width: 0).Frame, 96, CancellationToken.None).IsEmpty, "A frame without an area.");
        Assert.IsTrue(service.RenderPicture(ChartTestDeck.NewFrame(), 96, CancellationToken.None).IsEmpty, "A frame without a presentation.");
    }

    [TestMethod]
    public void Render_WhatCannotBe_IsRefused()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        var service = new ChartSnapshotService(deck.Fonts);

        StringAssert.Contains(Assert.ThrowsExactly<NotSupportedException>(() => service.Render(chart.Frame, new ChartSnapshotRequest(ChartSnapshotFormat.Svg))).Message, "PowerSharp.Export.Svg");
        Assert.AreEqual("frame", Assert.ThrowsExactly<ArgumentException>(() => service.Render(deck.AddColumns(height: 0).Frame)).ParamName);
        _ = Assert.ThrowsExactly<ArgumentException>(() => service.Render(ChartTestDeck.NewFrame()));
    }
}
