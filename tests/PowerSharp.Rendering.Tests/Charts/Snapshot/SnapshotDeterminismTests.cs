// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Snapshot;

/// <summary>What pictures of charts promise besides their content (T17.23.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-163")]
[Requirement("FR-CHR-165")]
[Requirement("SR-CHR-063")]
public sealed class SnapshotDeterminismTests
{
    private static string Hash(ChartSnapshot picture)
    {
        return Convert.ToHexString(SHA256.HashData(picture.Bytes.Span));
    }

    [TestMethod]
    public void EqualRequests_GiveEqualBytes_AlsoOnManyThreadsAndWithANewService()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 5, width: 200, height: 150);
        var service = new ChartSnapshotService(deck.Fonts);
        string expected = Hash(service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 96)));

        string[] hashes = new string[4];
        _ = Parallel.For(0, hashes.Length, i => hashes[i] = Hash((i % 2 == 0 ? service : new ChartSnapshotService(deck.Fonts)).Render(chart.Frame, new ChartSnapshotRequest(Dpi: 96))));

        ChartTestDeck.AssertItems(string.Join('|', Enumerable.Repeat(expected, hashes.Length)), hashes);
    }

    [TestMethod]
    public void AChange_GivesAnotherVersionAndPicture()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(width: 200, height: 150);
        var service = new ChartSnapshotService(deck.Fonts);
        ChartSnapshot before = service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 96));
        Assert.AreEqual(deck.Presentation.Version, before.ModelVersion);

        _ = chart.SetTitle("Sales");
        ChartSnapshot after = service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 96));

        Assert.AreEqual(deck.Presentation.Version, after.ModelVersion);
        Assert.IsGreaterThan(before.ModelVersion, after.ModelVersion);
        Assert.AreNotEqual(Hash(before), Hash(after));
    }

    [TestMethod]
    public void Limits_FailThePicture()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 3);
        var service = new ChartSnapshotService(deck.Fonts);

        ResourceLimitExceededException points = Assert.ThrowsExactly<ResourceLimitExceededException>(() => service.Render(chart.Frame, new ChartSnapshotRequest { Limits = new ChartRenderLimits { MaxPlottedPointsPerChart = 5 } }));
        Assert.AreEqual("MaxPlottedPointsPerChart", points.LimitId.ToString());

        // 6 of 6 points are within the limit.
        Assert.IsFalse(service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 24) { Limits = new ChartRenderLimits { MaxPlottedPointsPerChart = 6 } }).Bytes.IsEmpty);
    }

    [TestMethod]
    public void TooManyPixels_FailThePicture_AndASaveGetsNone()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(width: 1500, height: 1500);
        var service = new ChartSnapshotService(deck.Fonts);

        // 100,000 by 100,000 pixels.
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 4800)));
        Assert.IsTrue(((IChartSnapshotService)service).RenderPicture(chart.Frame, 4800, CancellationToken.None).IsEmpty);
    }

    [TestMethod]
    public void Cancellation_IsHonoured()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => new ChartSnapshotService(deck.Fonts).Render(chart.Frame, cancellationToken: new CancellationToken(true)));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => ((IChartSnapshotService)new ChartSnapshotService(deck.Fonts)).RenderPicture(chart.Frame, 96, new CancellationToken(true)));
    }
}
