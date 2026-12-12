// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Content;

/// <summary>
/// Tests of the solid-color writer (T27.04.01): DeviceRGB operators with 1/10,000 rounding and silent clamping (FR-PDF-080, FR-PDF-087),
/// and the routing of alpha below 1 to interned ExtGStates (FR-PDF-090, SR-PDF-040) with the knowledge of the opacity in effect, which
/// <c>Q</c> restores. The expected texts are written by hand from ISO 32000-2 sections 8.4.5 and 8.6.4.3.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorWriterTests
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

    private static string Render(Action<PdfContentWriter> write, FakeRegistry? registry = null, PdfResourceScope? scope = null, bool inherits = false)
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        var settings = new PdfContentWriterSettings
        {
            OneOperatorPerLine = true,
            InheritsGraphicsState = inherits,
            OpacityStates = registry is null ? null : new OpacityStateBinding(registry, scope ?? new PdfResourceScope()),
        };
        var writer = new PdfContentWriter(output, settings);
        write(writer);
        writer.Finish();
        return Encoding.ASCII.GetString(output.WrittenSpan);
    }

    // Rounding and clamping ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-080")]
    public void Components_AreRoundedToTenThousandths()
    {
        // 1/3 is 0.3333..., 0.66666 and 0.12346 round up at the fourth decimal place.
        Assert.AreEqual("0.3333 0.6667 0.1235 rg\n", Render(static w => w.SetFillColor(new ColorF(1f / 3f, 0.66666f, 0.12346f, 1))));
        Assert.AreEqual("0.3333 0.6667 0.1235 RG\n", Render(static w => w.SetStrokeColor(new ColorF(1f / 3f, 0.66666f, 0.12346f, 1))));
        Assert.AreEqual("0.5 0.25 0.125 rg\n", Render(static w => w.SetFillColor(new ColorF(0.5f, 0.25f, 0.125f, 1))));
    }

    [TestMethod]
    [Requirement("FR-PDF-080")]
    public void ComponentsThatRoundToTheEnds_AreWrittenAsIntegers()
    {
        Assert.AreEqual("1 0 1 rg\n", Render(static w => w.SetFillColor(new ColorF(0.99996f, 0.00004f, 1f, 1))));
    }

    [TestMethod]
    [Requirement("FR-PDF-087")]
    public void ComponentsOutsideTheUnitRange_AreClampedWithoutReport()
    {
        Assert.AreEqual("0 1 0 rg\n", Render(static w => w.SetFillColor(new ColorF(-1f, 2f, float.NaN, 1))));
        Assert.AreEqual("1 0 1 RG\n", Render(static w => w.SetStrokeColor(new ColorF(float.PositiveInfinity, float.NegativeInfinity, 7.5f, 1))));

        using PooledBufferWriter output = new(initialCapacity: 1);
        var writer = new PdfContentWriter(output);
        writer.SetFillColor(new ColorF(-1f, 2f, float.NaN, 1));
        writer.SetStrokeColor(new ColorF(float.PositiveInfinity, -3f, 0f, 1));
        Assert.AreEqual(0, writer.ClampedValueCount, "Clamping a color is silent.");
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void TheSameColor_IsWrittenOnce()
    {
        Assert.AreEqual("1 0 0 rg\n0 0 1 rg\n", Render(static w =>
        {
            w.SetFillColor(s_red);
            w.SetFillColor(s_red);
            w.SetFillColor(new ColorF(0, 0, 1, 1));
        }));

        // 0.12341 and 0.12342 are both 0.1234 as written.
        Assert.AreEqual("0.1234 0 0 RG\n", Render(static w =>
        {
            w.SetStrokeColor(new ColorF(0.12341f, 0, 0, 1));
            w.SetStrokeColor(new ColorF(0.12342f, 0, 0, 1));
        }));
    }

    // Alpha routing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-040")]
    public void FillAlpha_RequestsAnExtGStateWithLowercaseCa()
    {
        var registry = new FakeRegistry();
        Assert.AreEqual("1 0 0 rg\n/GS1 gs\n", Render(static w => w.SetFillColor(new ColorF(1, 0, 0, 0.5f)), registry));
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 5000) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("SR-PDF-040")]
    public void StrokeAlpha_RequestsAnExtGStateWithUppercaseCa()
    {
        var registry = new FakeRegistry();
        Assert.AreEqual("0 0 1 RG\n/GS1 gs\n", Render(static w => w.SetStrokeColor(new ColorF(0, 0, 1, 0.25f)), registry));
        CollectionAssert.AreEqual(new (long?, long?)[] { (2500, null) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("FR-PDF-090")]
    public void AnAlphaInEffect_IsNotRequestedAgain()
    {
        var registry = new FakeRegistry();
        string text = Render(
            static w =>
            {
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
                w.SetFillColor(new ColorF(0, 1, 0, 0.5f));
            },
            registry);
        Assert.AreEqual("1 0 0 rg\n/GS1 gs\n0 1 0 rg\n", text);
        Assert.HasCount(1, registry.Requests);
    }

    [TestMethod]
    [Requirement("FR-PDF-090")]
    public void FillAndStrokeAlpha_AreIndependent()
    {
        var registry = new FakeRegistry();
        var scope = new PdfResourceScope();
        string text = Render(
            static w =>
            {
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
                w.SetStrokeColor(new ColorF(0, 0, 1, 0.5f));
                w.SetFillColor(new ColorF(1, 0, 0, 0.25f));
            },
            registry,
            scope);
        Assert.AreEqual("1 0 0 rg\n/GS1 gs\n0 0 1 RG\n/GS2 gs\n/GS3 gs\n", text);
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 5000), (5000, null), (null, 2500) }, registry.Requests);
        Assert.AreEqual(3, scope.GetCount(PdfResourceKind.ExtGState));
    }

    [TestMethod]
    [Requirement("FR-PDF-090")]
    public void ReturningToOpaque_ResetsTheOpacity()
    {
        var registry = new FakeRegistry();
        string text = Render(
            static w =>
            {
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
                w.SetFillColor(new ColorF(1, 0, 0, 1));
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
            },
            registry);

        // The ExtGState with /ca 0.5 is interned: the third request returns the first name.
        Assert.AreEqual("1 0 0 rg\n/GS1 gs\n/GS2 gs\n/GS1 gs\n", text);
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 5000), (null, 10000), (null, 5000) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("FR-PDF-090")]
    public void OpaqueColorsOnAnOpaquePage_RequestNothing()
    {
        var registry = new FakeRegistry();
        Assert.AreEqual("1 0 0 rg\n0 0 1 RG\n", Render(static w =>
        {
            w.SetFillColor(s_red);
            w.SetStrokeColor(new ColorF(0, 0, 1, 1));
        }, registry));
        Assert.IsEmpty(registry.Requests);
    }

    [TestMethod]
    [Requirement("FR-PDF-080")]
    [Requirement("FR-PDF-087")]
    public void Alpha_IsRoundedAndClamped()
    {
        var registry = new FakeRegistry();
        string text = Render(
            static w =>
            {
                w.SetFillColor(new ColorF(1, 0, 0, 0.99996f));
                w.SetFillColor(new ColorF(1, 0, 0, 7f));
                w.SetFillColor(new ColorF(1, 0, 0, float.NaN));
                w.SetFillColor(new ColorF(1, 0, 0, 0.00004f));
                w.SetFillColor(new ColorF(1, 0, 0, -2f));
                w.SetFillColor(new ColorF(1, 0, 0, 0.33333f));
            },
            registry);

        // Alpha that rounds to 1, above 1, or NaN is opaque and writes nothing; alpha that rounds to 0 or below 0 is 0; 0.33333 is 0.3333.
        Assert.AreEqual("1 0 0 rg\n/GS1 gs\n/GS2 gs\n", text);
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 0), (null, 3333) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void Restore_ForgetsTheOpacitySetInsideTheScope()
    {
        var registry = new FakeRegistry();
        string text = Render(
            static w =>
            {
                w.SetFillColor(s_red);
                Assert.IsTrue(w.TrySaveState());
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
                w.RestoreState();

                // Back on the opaque state: color and opacity are the ones saved, so nothing is written.
                w.SetFillColor(s_red);
                Assert.IsTrue(w.TrySaveState());
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
                w.RestoreState();
            },
            registry);
        Assert.AreEqual("1 0 0 rg\nq\n/GS1 gs\nQ\nq\n/GS1 gs\nQ\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void AnExtGStateOfAnotherKind_MakesTheOpacitiesUnknown()
    {
        var registry = new FakeRegistry();
        string text = Render(
            static w =>
            {
                w.SetFillColor(s_red);
                w.SetExtGState("GS9");
                w.SetFillColor(s_red);
            },
            registry);

        // GS9 may have changed /ca, so the opaque fill sets it again.
        Assert.AreEqual("1 0 0 rg\n/GS9 gs\n/GS1 gs\n", text);
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 10000) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void AStreamThatInheritsItsState_SetsTheOpacityOnTheFirstColor()
    {
        var registry = new FakeRegistry();
        Assert.AreEqual("1 0 0 rg\n/GS1 gs\n", Render(static w => w.SetFillColor(s_red), registry, inherits: true));
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 10000) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("SR-PDF-040")]
    public void WithoutAnOpacitySource_AlphaIsIgnored()
    {
        Assert.AreEqual("1 0 0 rg\n", Render(static w =>
        {
            Assert.IsFalse(w.AppliesColorAlpha);
            w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
        }));
        _ = Render(static w => Assert.IsTrue(w.AppliesColorAlpha), new FakeRegistry());
    }

    [TestMethod]
    [Requirement("FR-PDF-037")]
    public void TheExtGStates_AreListedInTheResourceScope()
    {
        var scope = new PdfResourceScope();
        _ = Render(
            static w =>
            {
                w.SetFillColor(new ColorF(1, 0, 0, 0.5f));
                w.SetStrokeColor(new ColorF(0, 0, 1, 0.5f));
            },
            new FakeRegistry(),
            scope);

        // The fake registry numbers the objects from 10 in the order of the requests.
        Assert.IsTrue(scope.TryGetName(PdfResourceKind.ExtGState, 10, out string? first));
        Assert.AreEqual("GS1", first);
        Assert.IsTrue(scope.TryGetName(PdfResourceKind.ExtGState, 11, out string? second));
        Assert.AreEqual("GS2", second);
        Assert.IsFalse(scope.TryGetName(PdfResourceKind.ExtGState, 12, out _));
    }

    // Paths -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-040")]
    public void FillPath_WritesTheOpacityBeforeThePath()
    {
        var registry = new FakeRegistry();
        Assert.AreEqual(
            "1 0 0 rg\n/GS1 gs\n0 0 100 50 re\nf\n",
            Render(static w => w.FillPath(s_rect, FillRule.NonZero, new ColorF(1, 0, 0, 0.5f)), registry));
    }

    [TestMethod]
    [Requirement("SR-PDF-040")]
    public void StrokePath_WritesTheStrokeOpacityBeforeThePath()
    {
        var registry = new FakeRegistry();
        Assert.AreEqual(
            "0 0 1 RG\n/GS1 gs\n0 0 m\n10 0 l\nS\n",
            Render(static w => w.StrokePath(s_line, new StrokeStyle(1), new ColorF(0, 0, 1, 0.5f)), registry));
        CollectionAssert.AreEqual(new (long?, long?)[] { (5000, null) }, registry.Requests);
    }

    [TestMethod]
    [Requirement("SR-PDF-040")]
    public void AStrokeDrawnAsItsOutline_UsesTheFillOpacityWithTheStrokeColor()
    {
        var registry = new FakeRegistry();
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(20, 0)).ToPath();
        var style = new StrokeStyle(2, StrokeCap.Round, dashArray: [4, 4], capsOnDashes: false);
        string text = Render(w => w.StrokePath(path, style, new ColorF(0, 0, 1, 0.5f)), registry);
        Assert.StartsWith("0 0 1 rg\n/GS1 gs\n", text);
        CollectionAssert.AreEqual(new (long?, long?)[] { (null, 5000) }, registry.Requests);
    }

    // Page emitter -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-040")]
    public void PageEmitter_WritesSemiTransparentSolidPaintsWhenTheWriterAppliesAlpha()
    {
        const string Header = "psdl-text 1\npage Slide 0 \"alpha\"\nsize 200 100\nbackground none\n";
        const string Body =
            "path1 = M 10 10 L 40 10 L 40 30 L 10 30 Z\n" +
            "paint1 = Solid rgba(1 0 0 1)\n" +
            "paint2 = Solid rgba(1 0 0 0.5)\n" +
            "paint3 = Solid rgba(1 0 0 0)\n" +
            "FillPath path1 paint1 NonZero\n" +
            "FillPath path1 paint2 NonZero\n" +
            "FillPath path1 paint3 NonZero\n" +
            "FillPath path1 paint1 NonZero\n";

        var registry = new FakeRegistry();
        var scope = new PdfResourceScope();
        using PooledBufferWriter output = new(initialCapacity: 1);
        var settings = new PdfContentWriterSettings { OneOperatorPerLine = true, OpacityStates = new OpacityStateBinding(registry, scope) };
        var emitter = new PdfPageEmitter(new PdfContentWriter(output, settings), scope);
        emitter.EmitPage(ExportedPdf.Read(Header + Body));

        // The fully transparent fill draws nothing; the last opaque fill resets /ca. A closed axis-aligned path is written as re.
        const string Rect = "10 10 30 20 re\n";
        string expected = "1 0 0 -1 0 100 cm\n1 0 0 rg\n" + Rect + "f\n/GS1 gs\n" + Rect + "f\n/GS2 gs\n" + Rect + "f\n";
        Assert.AreEqual(expected, Encoding.ASCII.GetString(output.WrittenSpan));
        Assert.AreEqual(2, scope.GetCount(PdfResourceKind.ExtGState));
    }

    /// <summary>A registry that numbers the ExtGStates from 10 in the order of their first request and records every request.</summary>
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
