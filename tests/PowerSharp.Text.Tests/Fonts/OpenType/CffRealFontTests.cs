// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>
/// The CFF reader on a real CID-keyed font of the bundled test font set (spec 36 FR-TST-023): Noto Sans CJK SC. The test is
/// inconclusive when the font is not in the corpus cache; it never reads the system fonts (FR-TST-005).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CffRealFontTests
{
    [TestMethod]
    [Requirement("FR-LYT-013")]
    [Requirement("FR-LYT-014")]
    public void NotoSansCjk_EveryGlyphDraws_WithTheWidthOfHmtx_InsideTheFontBox()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        TestFontFile font = TestFontFiles.Get("Noto Sans CJK SC");
        var directory = SfntDirectory.Open(TableSource.FromMemory(font.ReadAllBytes(), reporter, font.FileName), 0, reporter);
        HeadTable head = HeadTable.Load(directory, reporter)!;
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        HmtxTable hmtx = HmtxTable.Load(directory, reporter, HheaTable.Load(directory, reporter), maxp.GlyphCount)!;
        CffTable cff = CffTable.Load(directory, reporter)!;

        Assert.IsNotNull(cff);
        Assert.IsTrue(cff.IsCidKeyed);
        Assert.AreEqual("Adobe", cff.Registry);
        Assert.AreEqual("Identity", cff.Ordering);
        Assert.StartsWith("NotoSansCJK", cff.FontName);
        Assert.AreEqual(maxp.GlyphCount, cff.GlyphCount);
        Assert.IsGreaterThan(1, cff.FontDictCount);

        int widthMismatches = 0;
        var bounds = new BoundsSink();
        for (int gid = 0; gid < cff.GlyphCount; gid++)
        {
            Assert.IsTrue(cff.TryDrawGlyph(gid, bounds, out float width), "glyph " + gid);
            if (width != hmtx.GetAdvance(gid))
            {
                widthMismatches++;
            }
        }

        Assert.AreEqual(0, widthMismatches, "Glyphs whose charstring width differs from hmtx.");
        Assert.IsTrue(bounds.MinX >= head.XMin && bounds.MinY >= head.YMin && bounds.MaxX <= head.XMax && bounds.MaxY <= head.YMax, $"{bounds.MinX} {bounds.MinY} {bounds.MaxX} {bounds.MaxY}");
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(0x4E00, 1, DisplayName = "one: a single stroke")]
    [DataRow(0x53E3, 2, DisplayName = "mouth: a box with a counter")]
    [DataRow(0x65E5, 3, DisplayName = "sun: a box with two counters")]
    public void NotoSansCjk_IdeographOutlines_HaveTheirContours(int codePoint, int contours)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        TestFontFile font = TestFontFiles.Get("Noto Sans CJK SC");
        var directory = SfntDirectory.Open(TableSource.FromMemory(font.ReadAllBytes(), reporter, font.FileName), 0, reporter);
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        CmapTable cmap = CmapTable.Load(directory, reporter, maxp.GlyphCount)!;
        CffTable cff = CffTable.Load(directory, reporter)!;
        Assert.IsTrue(cmap.TryGetGlyph(codePoint, out ushort glyph));
        var first = new RecordingPathSink();
        var second = new RecordingPathSink();
        var bounds = new BoundsSink();

        Assert.IsTrue(cff.TryDrawGlyph(glyph, first, out _));
        Assert.IsTrue(cff.TryDrawGlyph(glyph, second, out _));
        Assert.IsTrue(cff.TryDrawGlyph(glyph, bounds, out _));

        Assert.AreEqual(first.Text, second.Text);
        Assert.AreEqual(contours, first.Commands.Count(static c => c.StartsWith('M')));
        Assert.AreEqual(contours, first.Commands.Count(static c => c == "Z"));
        Assert.IsTrue(bounds.MaxX - bounds.MinX > 600, "The ideograph spans most of the em.");
        if (codePoint == 0x4E00)
        {
            Assert.IsTrue(bounds.MaxY - bounds.MinY < 150, "The stroke of one is thin.");
        }

        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    /// <summary>Collects the bounds of the on-curve points (move and segment end points).</summary>
    private sealed class BoundsSink : ICharstringPathSink
    {
        public float MinX { get; private set; } = float.MaxValue;

        public float MinY { get; private set; } = float.MaxValue;

        public float MaxX { get; private set; } = float.MinValue;

        public float MaxY { get; private set; } = float.MinValue;

        public void MoveTo(float x, float y)
        {
            Add(x, y);
        }

        public void LineTo(float x, float y)
        {
            Add(x, y);
        }

        public void CubicTo(float x1, float y1, float x2, float y2, float x, float y)
        {
            Add(x, y);
        }

        public void ClosePath()
        {
        }

        private void Add(float x, float y)
        {
            MinX = Math.Min(MinX, x);
            MinY = Math.Min(MinY, y);
            MaxX = Math.Max(MaxX, x);
            MaxY = Math.Max(MaxY, y);
        }
    }
}
