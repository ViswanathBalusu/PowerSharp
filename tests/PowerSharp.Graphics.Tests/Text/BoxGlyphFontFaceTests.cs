// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Text;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-061")]
public sealed class BoxGlyphFontFaceTests
{
    private static (Vector2 Min, Vector2 Max) Bounds(Path path)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (Vector2 point in path.Points)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        return (min, max);
    }

    // The signed area of a polygon from its line segments; positive for counter-clockwise (y up).
    private static float SignedArea(Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        float area = 0f;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 a = points[i];
            Vector2 b = points[(i + 1) % points.Length];
            area += (a.X * b.Y) - (b.X * a.Y);
        }

        return area / 2f;
    }

    public static IEnumerable<object[]> SampleGlyphs()
    {
        foreach (uint id in new uint[] { 0, 1, 2, 3, 0x00FF, 0x0F0F, 0x5555, 0xAAAA, 0x8000, 0x8001, 0xFFFE, 0xFFFF })
        {
            yield return new object[] { id };
        }
    }

    [TestMethod]
    [DynamicData(nameof(SampleGlyphs))]
    public void GetOutline_EveryGlyphHasTheSameBoxBounds(uint glyphId)
    {
        (Vector2 min, Vector2 max) = Bounds(BoxGlyphFontFace.Default.GetOutline(glyphId));

        Assert.AreEqual(new Vector2(BoxGlyphFontFace.BoxLeft, BoxGlyphFontFace.BoxBottom), min);
        Assert.AreEqual(new Vector2(BoxGlyphFontFace.BoxRight, BoxGlyphFontFace.BoxTop), max);
    }

    [TestMethod]
    public void GetOutline_GlyphZeroIsAPlainClosedRectangle()
    {
        Path outline = BoxGlyphFontFace.Default.GetOutline(0);

        Assert.AreEqual("M 0.05 0 L 0.55 0 L 0.55 0.7 L 0.05 0.7 Z", outline.ToString());
        Assert.AreEqual(1, outline.SubpathCount);
    }

    [TestMethod]
    public void GetOutline_NotchesFollowTheBitsOfTheGlyphId()
    {
        // 0x8000: only the leftmost slot is dented, so the top edge steps down at the slot boundary and back up at the left side.
        Path outline = BoxGlyphFontFace.Default.GetOutline(0x8000);
        float slotWidth = (BoxGlyphFontFace.BoxRight - BoxGlyphFontFace.BoxLeft) / BoxGlyphFontFace.NotchSlots;
        float floor = BoxGlyphFontFace.BoxTop - BoxGlyphFontFace.NotchDepth;

        Vector2[] points = outline.Points.ToArray();
        Assert.HasCount(7, points);
        Assert.AreEqual(new Vector2(BoxGlyphFontFace.BoxLeft + slotWidth, BoxGlyphFontFace.BoxTop), points[3]);
        Assert.AreEqual(new Vector2(BoxGlyphFontFace.BoxLeft + slotWidth, floor), points[4]);
        Assert.AreEqual(new Vector2(BoxGlyphFontFace.BoxLeft, floor), points[5]);
        Assert.AreEqual(new Vector2(BoxGlyphFontFace.BoxLeft, BoxGlyphFontFace.BoxTop), points[6]);
    }

    [TestMethod]
    public void GetOutline_DistinctGlyphsHaveDistinctOutlines_AndRoundTripThroughDecode()
    {
        var seen = new HashSet<Path>();
        for (uint id = 0; id < 4096; id++)
        {
            Path outline = BoxGlyphFontFace.Default.GetOutline(id);
            Assert.IsTrue(seen.Add(outline), "Glyph " + id + " repeats an earlier outline.");
        }

        foreach (uint id in new uint[] { 0, 1, 0x0F0F, 0x5555, 0xAAAA, 0x8000, 0xFFFF, 0x1234, 0xBEEF })
        {
            Assert.IsTrue(BoxGlyphFontFace.TryDecodeGlyphId(BoxGlyphFontFace.Default.GetOutline(id), out uint decoded));
            Assert.AreEqual(id, decoded);
        }

        for (uint id = 0; id < BoxGlyphFontFace.GlyphCountValue; id += 17)
        {
            Assert.IsTrue(BoxGlyphFontFace.TryDecodeGlyphId(BoxGlyphFontFace.Default.GetOutline(id), out uint decoded));
            Assert.AreEqual(id, decoded);
        }
    }

    [TestMethod]
    public void TryDecodeGlyphId_RejectsOtherOutlines()
    {
        var triangle = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(1f, 0f)).LineTo(new Vector2(0f, 1f)).Close().ToPath();

        Assert.IsFalse(BoxGlyphFontFace.TryDecodeGlyphId(Path.Empty, out uint empty));
        Assert.AreEqual(0u, empty);
        Assert.IsFalse(BoxGlyphFontFace.TryDecodeGlyphId(triangle, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => BoxGlyphFontFace.TryDecodeGlyphId(null!, out _));
    }

    [TestMethod]
    public void GetOutline_RunsCounterClockwiseAndIsDeterministic()
    {
        Path first = BoxGlyphFontFace.Default.GetOutline(0x1234);
        Path second = new BoxGlyphFontFace().GetOutline(0x1234);

        Assert.IsTrue(SignedArea(first) > 0f);
        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
    }

    [TestMethod]
    public void Metrics_AndAdvances_AreUniformInEmUnits()
    {
        BoxGlyphFontFace face = BoxGlyphFontFace.Default;

        Assert.AreEqual(new FontFaceMetrics(0.8f, -0.2f, 0.1f, 0.5f, -0.5f, 0f), face.Metrics);
        Assert.AreEqual(1000, face.UnitsPerEm);
        Assert.AreEqual(65536, face.GlyphCount);
        Assert.AreEqual(0.6f, face.GetHorizontalAdvance(0));
        Assert.AreEqual(0.6f, face.GetHorizontalAdvance(65535));
        Assert.AreEqual(1f, face.GetVerticalAdvance(0));
        Assert.AreEqual(1f, face.GetVerticalAdvance(65535));
        Assert.IsLessThanOrEqualTo(BoxGlyphFontFace.AdvanceEm, face.GetHorizontalAdvance(1), "The box lies inside the advance.");
        Assert.IsLessThanOrEqualTo(face.Metrics.Ascender, BoxGlyphFontFace.BoxTop);
    }

    [TestMethod]
    public void Members_RejectGlyphIdsBeyondTheGlyphCount()
    {
        BoxGlyphFontFace face = BoxGlyphFontFace.Default;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => face.GetOutline(65536));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => face.GetHorizontalAdvance(uint.MaxValue));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => face.GetVerticalAdvance(65536));
    }

    [TestMethod]
    public void Program_IsAMarkerBlobWhoseHashIsTheIdentityHash()
    {
        BoxGlyphFontFace face = BoxGlyphFontFace.Default;

        Assert.AreEqual(FontProgramFormat.TrueType, face.Program.Format);
        Assert.IsFalse(face.Program.Bytes.IsEmpty);
        CollectionAssert.AreEqual(face.Program.ContentHash.ToArray(), face.Identity.ContentHash.ToArray());
    }

    [TestMethod]
    public void Identity_FollowsTheConstructorArguments()
    {
        var plain = new BoxGlyphFontFace();
        var same = new BoxGlyphFontFace();
        var bold = new BoxGlyphFontFace(weight: 700);
        var italic = new BoxGlyphFontFace(style: FontFaceStyle.Italic);
        var named = new BoxGlyphFontFace("Other", faceIndex: 1);

        Assert.AreEqual(BoxGlyphFontFace.DefaultFamily, plain.Identity.Family);
        Assert.AreEqual(plain.Identity, same.Identity);
        Assert.AreNotEqual(plain.Identity, bold.Identity);
        Assert.AreEqual(700, bold.Identity.Weight);
        Assert.AreNotEqual(plain.Identity, italic.Identity);
        Assert.AreEqual(FontFaceStyle.Italic, italic.Identity.Style);
        Assert.AreEqual("Other", named.Identity.Family);
        Assert.AreEqual(1, named.Identity.FaceIndex);
        Assert.AreEqual(FontFaceStretch.Normal, plain.Identity.Stretch);
        Assert.IsFalse(plain.Identity.ContentHash.SequenceEqual(bold.Identity.ContentHash), "The marker program, and so the hash, differs by weight.");
        Assert.ThrowsExactly<ArgumentNullException>(() => new BoxGlyphFontFace(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new BoxGlyphFontFace(string.Empty));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BoxGlyphFontFace(weight: 0));
    }

    [TestMethod]
    public void Face_IsUsableThroughTheInterfaceFromManyThreads()
    {
#pragma warning disable CA1859 // The test exercises the interface contract, not the concrete type.
        IFontFaceRef face = BoxGlyphFontFace.Default;
#pragma warning restore CA1859
        int failures = 0;

        System.Threading.Tasks.Parallel.For(0, 64, i =>
        {
            uint id = (uint)(i * 997);
            if (!BoxGlyphFontFace.TryDecodeGlyphId(face.GetOutline(id), out uint decoded) || decoded != id)
            {
                System.Threading.Interlocked.Increment(ref failures);
            }
        });

        Assert.AreEqual(0, failures);
    }
}
