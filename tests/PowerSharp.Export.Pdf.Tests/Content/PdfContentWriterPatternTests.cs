// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Content;

/// <summary>
/// Tests of the pattern fills and strokes of the content writer (T27.07.02): the operators of ISO 32000-2 sections 8.6.6.2 and 8.7.3.3
/// (<c>/Pattern cs</c>, <c>/Pn scn</c>), the scope around them that restores the color, the opacity that a pattern paint resets, and the
/// depth-limit signal. The expected texts are written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfContentWriterPatternTests
{
    private static readonly ColorF s_red = new(1, 0, 0, 1);
    private static readonly Path s_rect = new PathBuilder()
        .MoveTo(new Vector2(0, 0))
        .LineTo(new Vector2(100, 0))
        .LineTo(new Vector2(100, 50))
        .LineTo(new Vector2(0, 50))
        .Close()
        .ToPath();

    private static readonly Path s_line = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).ToPath();

    private static string Render(Action<PdfContentWriter> write, FakeRegistry? registry = null, int maxSaveDepth = int.MaxValue)
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        var settings = new PdfContentWriterSettings
        {
            OneOperatorPerLine = true,
            MaxSaveDepth = maxSaveDepth,
            OpacityStates = registry is null ? null : new OpacityStateBinding(registry, new PdfResourceScope()),
        };
        var writer = new PdfContentWriter(output, settings);
        write(writer);
        writer.Finish();
        return Encoding.ASCII.GetString(output.WrittenSpan);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Fill_WritesThePatternColorSpaceAndThePatternInAScopeOfItsOwn()
    {
        string text = Render(static w => Assert.IsTrue(w.TryFillPathWithPattern(s_rect, FillRule.NonZero, "P1")));
        Assert.AreEqual("q\n/Pattern cs\n/P1 scn\n0 0 100 50 re\nf\nQ\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Fill_WithTheEvenOddRule_WritesFStar()
    {
        string text = Render(static w => Assert.IsTrue(w.TryFillPathWithPattern(s_rect, FillRule.EvenOdd, "P7")));
        Assert.AreEqual("q\n/Pattern cs\n/P7 scn\n0 0 100 50 re\nf*\nQ\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Fill_AfterASolidColor_RestoresThatColor()
    {
        // The q saves red and the Q brings it back, so a second red fill writes no rg.
        string text = Render(static w =>
        {
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            Assert.IsTrue(w.TryFillPathWithPattern(s_rect, FillRule.NonZero, "P1"));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
        });
        Assert.AreEqual(
            "1 0 0 rg\n0 0 100 50 re\nf\nq\n/Pattern cs\n/P1 scn\n0 0 100 50 re\nf\nQ\n0 0 100 50 re\nf\n",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Fill_UnderAPendingTransform_WritesItBeforeTheScope()
    {
        string text = Render(static w =>
        {
            Assert.IsTrue(w.TryPushTransform(Matrix3x2.CreateScale(2)));
            Assert.IsTrue(w.TryFillPathWithPattern(s_rect, FillRule.NonZero, "P1"));
            w.PopTransform();
        });
        Assert.AreEqual("q\n2 0 0 2 0 0 cm\nq\n/Pattern cs\n/P1 scn\n0 0 100 50 re\nf\nQ\nQ\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void EmptyPath_DrawsNothing()
    {
        Assert.AreEqual(string.Empty, Render(static w => Assert.IsTrue(w.TryFillPathWithPattern(Path.Empty, FillRule.NonZero, "P1"))));
        Assert.AreEqual(string.Empty, Render(static w => Assert.IsTrue(w.TryStrokePathWithPattern(Path.Empty, new StrokeStyle(1), "P1"))));
    }

    [TestMethod]
    [Requirement("FR-PDF-066")]
    public void Fill_ThatWouldExceedTheDepthLimit_WritesNothingAndSaysSo()
    {
        // One pending transform and the q of the pattern scope make two levels.
        string text = Render(
            static w =>
            {
                Assert.IsTrue(w.TryPushTransform(Matrix3x2.CreateScale(2)));
                Assert.IsFalse(w.TryFillPathWithPattern(s_rect, FillRule.NonZero, "P1"));
                Assert.IsFalse(w.TryStrokePathWithPattern(s_line, new StrokeStyle(1), "P1"));
                w.PopTransform();
            },
            maxSaveDepth: 1);
        Assert.AreEqual(string.Empty, text);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Fill_AfterATranslucentColor_SetsTheOpacityBackToOneInsideTheScope()
    {
        // A pattern paint has no alpha of its own, so the 0.5 of the red fill must not leak into it; after the Q it is in effect again,
        // so a second translucent red needs no gs.
        var registry = new FakeRegistry();
        string text = Render(
            static w =>
            {
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
                Assert.IsTrue(w.TryFillPathWithPattern(s_rect, FillRule.NonZero, "P1"));
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
            },
            registry);

        Assert.AreEqual("1 0 0 rg\n/GS1 gs\nq\n/GS2 gs\n/Pattern cs\n/P1 scn\n0 0 100 50 re\nf\nQ\n", text);
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 5000L), (null, 10000L) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Fill_OnAnOpaquePage_NeedsNoOpacityState()
    {
        var registry = new FakeRegistry();
        string text = Render(static w => Assert.IsTrue(w.TryFillPathWithPattern(s_rect, FillRule.NonZero, "P1")), registry);
        Assert.AreEqual("q\n/Pattern cs\n/P1 scn\n0 0 100 50 re\nf\nQ\n", text);
        Assert.IsEmpty(registry.Requests);
    }

    [TestMethod]
    [Requirement("SR-PDF-045")]
    public void Stroke_WritesTheStrokeColorSpaceAndTheStrokeParametersInTheScope()
    {
        var registry = new FakeRegistry();
        string text = Render(
            static w =>
            {
                w.SetStrokeColor(new ColorF(1, 0, 0, 0.5f));
                Assert.IsTrue(w.TryStrokePathWithPattern(s_line, new StrokeStyle(2), "P3"));
            },
            registry);

        // The width is set inside the scope and so does not outlive it; the stroke opacity of 0.5 is reset inside as well.
        Assert.AreEqual("1 0 0 RG\n/GS1 gs\nq\n2 w\n/GS2 gs\n/Pattern CS\n/P3 SCN\n0 0 m\n10 0 l\nS\nQ\n", text);
        CollectionAssert.AreEqual(new (long?, long?)[] { (5000L, null), (10000L, null) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("SR-PDF-045")]
    public void Stroke_ThatNeedsAnOutline_FillsTheOutlineWithThePattern()
    {
        // Dashes with round caps and no caps on the dashes cannot be written with d (FR-PDF-056); the outline is filled instead.
        var style = new StrokeStyle(4, StrokeCap.Round, dashArray: [4, 4], capsOnDashes: false);
        string text = Render(w => Assert.IsTrue(w.TryStrokePathWithPattern(s_line, style, "P1")));

        Assert.StartsWith("q\n/Pattern cs\n/P1 scn\n", text);
        Assert.EndsWith("f\nQ\n", text);
        Assert.DoesNotContain("SCN", text);
        Assert.DoesNotContain("\nS\n", text);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        var writer = new PdfContentWriter(output);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.TryFillPathWithPattern(null!, FillRule.NonZero, "P1"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.TryFillPathWithPattern(s_rect, FillRule.NonZero, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.TryStrokePathWithPattern(s_line, null!, "P1"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.TryFillPathWithPattern(s_rect, FillRule.NonZero, "P\0"));
    }

    private sealed class FakeRegistry : IExtGStateRegistry
    {
        private readonly Dictionary<(long?, long?), int> _numbers = [];

        public List<(long?, long?)> Requests { get; } = [];

        public int GetOpacityState(long? strokingAlphaUnits, long? nonStrokingAlphaUnits)
        {
            (long?, long?) key = (strokingAlphaUnits, nonStrokingAlphaUnits);
            Requests.Add(key);
            if (!_numbers.TryGetValue(key, out int number))
            {
                number = 10 + _numbers.Count;
                _numbers.Add(key, number);
            }

            return number;
        }
    }
}
