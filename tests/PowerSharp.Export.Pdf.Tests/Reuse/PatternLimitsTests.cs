// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Reuse;

/// <summary>
/// Tests of the pattern limits (T27.07.04, spec 27 FR-PDF-134): a tile under 0.5 pt, or a fill that needs more than 1,000,000 tiles, is
/// over the limits and reported as <c>PS2712</c>; exactly the limit is within. The expected numbers are worked out by hand: a tile of w by h
/// points covers a fill of W by H points with ceil(W / w) by ceil(H / h) cells when the fill starts at a tile corner.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PatternLimitsTests
{
    private static readonly Matrix3x2 s_identity = Matrix3x2.Identity;

    // A page flip as the page emitter has it: y down in the display list, y up in the file. It does not change any length.
    private static readonly Matrix3x2 s_flip = new(1f, 0f, 0f, -1f, 0f, 792f);

    private static PatternLimitCheck Evaluate(RectangleF tile, Matrix3x2 tileToCommand, Matrix3x2 commandToPage, RectangleF cover)
    {
        return PatternLimits.Evaluate(tile, tileToCommand, commandToPage, cover);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void Thresholds_AreTheValuesOfTheSpecification()
    {
        Assert.AreEqual(0.5, PatternLimits.MinimumTileSize);
        Assert.AreEqual(1_000_000L, PatternLimits.MaximumTileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void OrdinaryTile_IsWithin_AndTheCountIsTheNumberOfCells()
    {
        // 8 x 8 pt tiles over 100 x 50 pt: ceil(100 / 8) = 13 columns by ceil(50 / 8) = 7 rows.
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 8, 8), s_identity, s_flip, new RectangleF(0, 0, 100, 50));

        Assert.IsTrue(check.IsWithin);
        Assert.AreEqual(PatternLimitVerdict.Within, check.Verdict);
        Assert.AreEqual(8.0, check.TileWidth, 1e-9);
        Assert.AreEqual(8.0, check.TileHeight, 1e-9);
        Assert.AreEqual(91L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TileWidthBelowHalfAPoint_IsTooSmall()
    {
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 0.375f, 8), s_identity, s_identity, new RectangleF(0, 0, 10, 10));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, check.Verdict);
        Assert.AreEqual(0.375, check.TileWidth, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TileHeightBelowHalfAPoint_IsTooSmall()
    {
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 8, 0.375f), s_identity, s_identity, new RectangleF(0, 0, 10, 10));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, check.Verdict);
        Assert.AreEqual(0.375, check.TileHeight, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TileOfExactlyHalfAPoint_IsWithin()
    {
        // 0.5 pt is allowed; 0.5 is exact in binary. The fill is 4 x 4 pt, so 8 x 8 tiles.
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 0.5f, 0.5f), s_identity, s_identity, new RectangleF(0, 0, 4, 4));

        Assert.AreEqual(PatternLimitVerdict.Within, check.Verdict);
        Assert.AreEqual(64L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TileJustBelowHalfAPoint_IsTooSmall()
    {
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 0.49f, 0.5f), s_identity, s_identity, new RectangleF(0, 0, 4, 4));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, check.Verdict);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TileSizeIsMeasuredOnThePage_NotInTileSpace()
    {
        // A 1 x 1 tile scaled by 0.25 in the paint transform is a quarter of a point: too small. Scaled by 2 in the page matrix it is half a point after
        // the paint scale 0.25 times the page scale 2: exactly 0.5, which is within.
        var paintScale = Matrix3x2.CreateScale(0.25f);
        var pageScale = Matrix3x2.CreateScale(2f);

        PatternLimitCheck small = Evaluate(new RectangleF(0, 0, 1, 1), paintScale, s_identity, new RectangleF(0, 0, 8, 8));
        PatternLimitCheck exact = Evaluate(new RectangleF(0, 0, 1, 1), paintScale, pageScale, new RectangleF(0, 0, 8, 8));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, small.Verdict);
        Assert.AreEqual(0.25, small.TileWidth, 1e-9);
        Assert.AreEqual(PatternLimitVerdict.Within, exact.Verdict);
        Assert.AreEqual(0.5, exact.TileWidth, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void RotatedTile_KeepsItsSideLengths()
    {
        // A 3-4-5 rotation: the matrix (0.6, 0.8, -0.8, 0.6) turns a 10 x 0.4 tile into sides of length 10 and 0.4, so the height is too small
        // however the sides point.
        Matrix3x2 rotation = new(0.6f, 0.8f, -0.8f, 0.6f, 0f, 0f);

        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 10, 0.4f), rotation, s_flip, new RectangleF(0, 0, 20, 20));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, check.Verdict);
        Assert.AreEqual(10.0, check.TileWidth, 1e-6);
        Assert.AreEqual(0.4, check.TileHeight, 1e-6);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void ExactlyOneMillionTiles_IsWithin()
    {
        // 1 x 1 pt tiles over 1,000 x 1,000 pt aligned to the grid: 1,000 x 1,000 = 1,000,000 cells.
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 1, 1), s_identity, s_identity, new RectangleF(0, 0, 1000, 1000));

        Assert.AreEqual(PatternLimitVerdict.Within, check.Verdict);
        Assert.AreEqual(1_000_000L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void OneTileMoreThanOneMillion_IsTooMany()
    {
        // 1,001 columns by 1,000 rows = 1,001,000 cells: over the limit although every tile is large enough.
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 1, 1), s_identity, s_identity, new RectangleF(0, 0, 1001, 1000));

        Assert.AreEqual(PatternLimitVerdict.TooManyTiles, check.Verdict);
        Assert.AreEqual(1_001_000L, check.TileCount);
        Assert.IsFalse(check.IsWithin);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void FillThatStartsMidTile_CountsTheCellsItTouches()
    {
        // The fill covers 0.5 .. 1000.5 on both axes of a 1 pt grid: cells 0 to 1000 touch it, which is 1,001 per axis (1,002,001 in all).
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 1, 1), s_identity, s_identity, new RectangleF(0.5f, 0.5f, 1000f, 1000f));

        Assert.AreEqual(PatternLimitVerdict.TooManyTiles, check.Verdict);
        Assert.AreEqual(1_002_001L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TileOriginOffset_ShiftsTheGrid()
    {
        // A tile rectangle at (0.5, 0.5) puts the grid lines at 0.5, 1.5, ...: a fill of 0.5 .. 1000.5 is exactly 1,000 cells wide.
        PatternLimitCheck check = Evaluate(new RectangleF(0.5f, 0.5f, 1, 1), s_identity, s_identity, new RectangleF(0.5f, 0.5f, 1000f, 1000f));

        Assert.AreEqual(PatternLimitVerdict.Within, check.Verdict);
        Assert.AreEqual(1_000_000L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void CountFollowsThePaintTransform()
    {
        // The paint doubles the tile to 2 x 2 pt, so the same fill of 1,001 x 1,000 pt needs 501 x 500 cells.
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 1, 1), Matrix3x2.CreateScale(2f), s_identity, new RectangleF(0, 0, 1001, 1000));

        Assert.AreEqual(PatternLimitVerdict.Within, check.Verdict);
        Assert.AreEqual(501L * 500L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void TinyTileOverAHugeFill_IsReportedAsTooSmall()
    {
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 0.1f, 0.1f), s_identity, s_identity, new RectangleF(0, 0, 100000, 100000));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, check.Verdict);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void CountOutOfRange_SaturatesInsteadOfOverflowing()
    {
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 1, 1), s_identity, s_identity, new RectangleF(0, 0, 3e38f, 3e38f));

        Assert.AreEqual(PatternLimitVerdict.TooManyTiles, check.Verdict);
        Assert.AreEqual(long.MaxValue, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void EmptyFill_NeedsNoTile()
    {
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 8, 8), s_identity, s_identity, new RectangleF(5, 5, 0, 10));

        Assert.AreEqual(PatternLimitVerdict.Within, check.Verdict);
        Assert.AreEqual(0L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void PaintThatCannotBeInverted_PaintsNothing_AndIsWithin()
    {
        // FR-DLS-037: a singular paint transform draws nothing, so there is nothing to rasterize.
        PatternLimitCheck check = Evaluate(new RectangleF(0, 0, 8, 8), new Matrix3x2(1f, 0f, 0f, 0f, 0f, 0f), s_identity, new RectangleF(0, 0, 100000, 100000));

        Assert.AreEqual(PatternLimitVerdict.Within, check.Verdict);
        Assert.AreEqual(0L, check.TileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void PaintOverload_UsesTheTileAndTheTransformOfThePaint()
    {
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0, 0, 1, 1), Matrix3x2.CreateScale(0.25f));

        PatternLimitCheck check = PatternLimits.Evaluate(paint, s_flip, new RectangleF(0, 0, 10, 10));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, check.Verdict);
        Assert.AreEqual(0.25, check.TileWidth, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void CheckOverLimit_ReportsPS2712WithTheReason()
    {
        CollectingDiagnosticsSink sink = new();
        PatternLimits limits = new(new DiagnosticsReporter(sink)) { PageIndex = 4 };
        var small = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0, 0, 0.25f, 4), null);
        var many = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0, 0, 1, 1), null);

        PatternLimitCheck first = limits.Check(small, s_identity, new RectangleF(0, 0, 10, 10));
        PatternLimitCheck second = limits.Check(many, s_identity, new RectangleF(0, 0, 2000, 2000));

        Assert.AreEqual(PatternLimitVerdict.TileTooSmall, first.Verdict);
        Assert.AreEqual(PatternLimitVerdict.TooManyTiles, second.Verdict);
        Assert.AreEqual(2, limits.RasterizedCount);
        Assert.HasCount(2, sink.Diagnostics);
        Diagnostic one = sink.Diagnostics[0];
        Assert.AreEqual("PS2712", one.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Info, one.Severity);
        Assert.AreEqual("4", ArgumentOf(one, "page"));
        Assert.AreEqual("TileTooSmall", ArgumentOf(one, "reason"));
        Assert.AreEqual("0.25", ArgumentOf(one, "tileWidth"));
        Assert.AreEqual("4", ArgumentOf(one, "tileHeight"));
        Diagnostic two = sink.Diagnostics[1];
        Assert.AreEqual("PS2712", two.Code.ToString());
        Assert.AreEqual("TooManyTiles", ArgumentOf(two, "reason"));
        Assert.AreEqual("4000000", ArgumentOf(two, "tiles"));
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void CheckOverLimit_FoldsRepeatsOfOneReasonOnOnePage()
    {
        CollectingDiagnosticsSink sink = new();
        PatternLimits limits = new(new DiagnosticsReporter(sink));
        var small = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0, 0, 0.25f, 4), null);

        for (int i = 0; i < 3; i++)
        {
            _ = limits.Check(small, s_identity, new RectangleF(0, 0, 10, 10));
        }

        Assert.AreEqual(3, limits.RasterizedCount);
        Assert.HasCount(1, sink.Diagnostics);
    }

    private static string? ArgumentOf(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(a => a.Key == name).Value;
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void CheckWithinTheLimits_ReportsNothing()
    {
        CollectingDiagnosticsSink sink = new();
        PatternLimits limits = new(new DiagnosticsReporter(sink));
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0, 0, 8, 8), null);

        PatternLimitCheck check = limits.Check(paint, s_flip, new RectangleF(0, 0, 100, 100));

        Assert.IsTrue(check.IsWithin);
        Assert.AreEqual(0, limits.RasterizedCount);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void CheckWithoutAReporter_StillCounts()
    {
        PatternLimits limits = new();
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0, 0, 0.25f, 0.25f), null);

        PatternLimitCheck check = limits.Check(paint, s_identity, new RectangleF(0, 0, 10, 10));

        Assert.IsFalse(check.IsWithin);
        Assert.AreEqual(1, limits.RasterizedCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void PaintOverloadRejectsNull()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PatternLimits.Evaluate(null!, s_identity, new RectangleF(0, 0, 1, 1)));
    }
}
