// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Transparency;

/// <summary>
/// Tests of the layer groups (T27.05.02, spec 27 FR-PDF-091, FR-PDF-092, FR-PDF-095, FR-PDF-099, SR-PDF-023, SR-PDF-060): which layers become
/// transparency group Form XObjects, the group dictionary, the ExtGState that paints the group, the clip around the invocation, the layers that
/// are written in place, and the bounds. The expected texts are worked out by hand from ISO 32000-2 sections 8.10, 11.6.5 and 11.6.6 (Table 147
/// for the group dictionary) and the display list of each scene; the objects are read back with <see cref="WrittenObjects"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LayerWriterTests
{
    private const string Flip = "1 0 0 -1 0 100 cm\n";
    private const string RedRect = "1 0 0 rg\n10 10 30 20 re\nf\n";
    private const string BlueRect = "0 0 1 rg\n20 15 30 20 re\nf\n";
    private const string GroupKeys = "/Group<</S/Transparency/I false/K false/CS/DeviceRGB>>";

    private static readonly SizeF s_pageSize = new(200, 100);
    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };
    private static readonly ColorF s_red = new(1, 0, 0, 1);
    private static readonly ColorF s_blue = new(0, 0, 1, 1);

    private sealed record Emitted(string Content, WrittenObjects Objects, PdfResourceScope Resources, int GroupCount, int TransparentGroupCount)
    {
        // The numbers of the Form XObjects that were written, ascending.
        public int[] Forms => [.. Objects.Order.Where(n => Objects[n].Contains("/Subtype/Form", StringComparison.Ordinal)).Order()];

        public string Form(int index)
        {
            return Objects[Forms[index]];
        }
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    private static void FillRed(DisplayListBuilder builder)
    {
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
    }

    private static void FillBlue(DisplayListBuilder builder)
    {
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
    }

    // Two overlapping fills inside a layer, then nothing else.
    private static DisplayList TwoFillsInLayer(LayerParams layer)
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(layer);
        FillRed(builder);
        FillBlue(builder);
        builder.PopLayer();
        return builder.Build();
    }

    private static Emitted Emit(
        DisplayList page,
        int pdfAPart = 0,
        bool colorAlpha = false,
        PdfContentWriterSettings? settings = null,
        Action<LayerWriter, PdfObjectWriter>? configure = null)
    {
        string content = string.Empty;
        PdfResourceScope scope = new();
        int groups = 0;
        int transparent = 0;
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            ExtGStateRegistry states = new(writer, pdfAPart);
            PdfContentWriterSettings contentSettings = settings ?? s_lines;
            LayerWriter layers = new(
                writer,
                streams,
                contentSettings,
                PdfStreamFilter.None,
                states,
                opacityStates: colorAlpha ? inner => new OpacityStateBinding(states, inner) : null);
            configure?.Invoke(layers, writer);
            using PooledBufferWriter output = new(initialCapacity: 1);
            PdfContentWriter pageWriter = new(output, colorAlpha ? contentSettings with { OpacityStates = new OpacityStateBinding(states, scope) } : contentSettings);
            PdfPageEmitter emitter = new(pageWriter, scope, layers: layers);
            emitter.EmitPage(page);
            content = Encoding.ASCII.GetString(output.WrittenSpan);
            groups = layers.GroupCount;
            transparent = layers.TransparentGroupCount;
        });
        return new Emitted(content, objects, scope, groups, transparent);
    }

    // The group Form XObject ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-091")]
    [Requirement("SR-PDF-023")]
    [Requirement("SR-PDF-060")]
    public void LayerWithOpacity_IsAGroupFormXObject_PaintedWithTheLayerExtGState()
    {
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(0.5f)));

        // q /GS1 gs /X1 Do Q: the ExtGState is object 3 (first named by the stream) and the group object 4.
        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n", emitted.Content);
        Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.5>>", emitted.Objects[3]);
        Assert.AreEqual("3,4", string.Join(',', emitted.Objects.Order.Order()));
        Assert.IsTrue(emitted.Resources.TryGetName(PdfResourceKind.ExtGState, 3, out string? state));
        Assert.AreEqual("GS1", state);
        Assert.IsTrue(emitted.Resources.TryGetName(PdfResourceKind.Form, 4, out string? form));
        Assert.AreEqual("X1", form);

        // The dictionary of Table 147 (never a knockout group, in DeviceRGB, not isolated), the box of the two fills (x 10 to 50, y 10 to 35)
        // and the commands of the layer in the space of the invoking content, which is why no /Matrix is needed.
        string body = emitted.Objects[4];
        Assert.StartsWith("<</Type/XObject/Subtype/Form/BBox[10 10 50 35]" + GroupKeys + "/Resources<<>>", body);
        Assert.DoesNotContain("/Matrix", body);
        Assert.Contains("stream\n" + RedRect + BlueRect + "\nendstream", body);
        Assert.AreEqual(1, emitted.GroupCount);
        Assert.AreEqual(1, emitted.TransparentGroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    [Requirement("SR-PDF-060")]
    public void IsolatedLayer_WritesIsolatedGroup_AndNeverAKnockoutGroup()
    {
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(0.5f, isolated: true)));

        Assert.Contains("/Group<</S/Transparency/I true/K false/CS/DeviceRGB>>", emitted.Form(0));
    }

    [TestMethod]
    [Requirement("FR-PDF-099")]
    public void EveryGroup_HasKnockoutFalse()
    {
        foreach (LayerParams layer in new[] { new LayerParams(0.25f), new LayerParams(0.75f, isolated: true), new LayerParams(1f, BlendMode.Screen) })
        {
            Assert.Contains("/K false", Emit(TwoFillsInLayer(layer)).Form(0));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    [Requirement("SR-PDF-060")]
    public void LayerWithABlendMode_SetsBlendModeAndBothOpacitiesInTheExtGState()
    {
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(1f, BlendMode.Multiply)));

        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n", emitted.Content);
        Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1/BM/Multiply>>", emitted.Objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void OpacityAndBlendMode_ShareOneExtGState_AcrossLayers()
    {
        DisplayListBuilder builder = new(s_pageSize);
        for (int i = 0; i < 3; i++)
        {
            builder.PushLayer(new LayerParams(0.5f));
            FillRed(builder);
            FillBlue(builder);
            builder.PopLayer();
        }

        Emitted emitted = Emit(builder.Build());

        // One ExtGState (interned by value), three groups. The page names the ExtGState once and the groups X1, X2 and X3 in order of use.
        Assert.AreEqual(3, emitted.GroupCount);
        Assert.AreEqual(1, emitted.Resources.GetCount(PdfResourceKind.ExtGState));
        Assert.AreEqual(3, emitted.Resources.GetCount(PdfResourceKind.Form));
        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n" + "q\n/GS1 gs\n/X2 Do\nQ\n" + "q\n/GS1 gs\n/X3 Do\nQ\n", emitted.Content);
    }

    // Layers that are written in place --------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void TrivialLayer_IsElided_WithoutAGroupOrAnObject()
    {
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(1f)));

        Assert.AreEqual(Flip + RedRect + BlueRect, emitted.Content);
        Assert.AreEqual(0, emitted.Objects.Count);
        Assert.AreEqual(0, emitted.GroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void IsolatedOpaqueLayer_WithoutBlendModes_IsElided()
    {
        // Isolation changes a pixel only when a blend mode inside the group would reach the backdrop.
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(1f, isolated: true)));

        Assert.AreEqual(Flip + RedRect + BlueRect, emitted.Content);
        Assert.AreEqual(0, emitted.Objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    [Requirement("FR-PDF-092")]
    public void IsolatedOpaqueLayer_WithABlendingLayerInside_KeepsItsGroupWithoutAnExtGState()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(1f, isolated: true));
        FillRed(builder);
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillBlue(builder);
        builder.PopLayer();
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        // The outer group has nothing to set: the stream is a bare Do. The inner layer is a group of its own, in the resources of the outer one.
        // The outer number is allocated first (3), then the inner ExtGState (4) and the inner group (5) are written, then the outer stream.
        Assert.AreEqual(Flip + "/X1 Do\n", emitted.Content);
        Assert.AreEqual("4,5,3", string.Join(',', emitted.Objects.Order));
        Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1/BM/Multiply>>", emitted.Objects[4]);
        Assert.StartsWith("<</Type/XObject/Subtype/Form/BBox[10 10 50 35]/Group<</S/Transparency/I true/K false/CS/DeviceRGB>>/Resources<</XObject<</X1 5 0 R>>/ExtGState<</GS1 4 0 R>>>>", emitted.Objects[3]);
        Assert.Contains("stream\n" + RedRect + "q\n/GS1 gs\n/X1 Do\nQ\n\nendstream", emitted.Objects[3]);
        Assert.AreEqual(1, emitted.TransparentGroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void IsolatedOpaqueLayer_DrawingASubListWithABlendingLayer_KeepsItsGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(new LayerParams(1f, BlendMode.Screen));
        sub.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        sub.PopLayer();
        SubListId id = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, isolated: true));
        builder.DrawList(id);
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        Assert.AreEqual(Flip + "/X1 Do\n", emitted.Content);
        Assert.AreEqual(2, emitted.GroupCount);
        Assert.Contains("/Group<</S/Transparency/I true/K false/CS/DeviceRGB>>", emitted.Objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void LayerWithoutPaintingCommands_WritesNothing()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        builder.PushTransform(Matrix3x2.CreateTranslation(5, 5));
        builder.PopTransform();
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        Assert.AreEqual(Flip, emitted.Content);
        Assert.AreEqual(0, emitted.Objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void SingleFill_InAnOpacityLayer_AppliesTheOpacityToTheFillInline()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        builder.PopLayer();
        FillBlue(builder);

        Emitted emitted = Emit(builder.Build(), colorAlpha: true);

        // The fill alpha 1 times the opacity 0.5 is /ca 0.5; the fill after the layer is opaque again, which needs its own ExtGState.
        Assert.AreEqual(Flip + "1 0 0 rg\n/GS1 gs\n10 10 30 20 re\nf\n0 0 1 rg\n/GS2 gs\n20 15 30 20 re\nf\n", emitted.Content);
        Assert.AreEqual("<</Type/ExtGState/ca 0.5>>", emitted.Objects[3]);
        Assert.AreEqual("<</Type/ExtGState/ca 1>>", emitted.Objects[4]);
        Assert.AreEqual(0, emitted.GroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void SingleFill_WithItsOwnAlpha_MultipliesTheTwo()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 0.8f))));
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build(), colorAlpha: true);

        Assert.AreEqual("<</Type/ExtGState/ca 0.4>>", emitted.Objects[3]);
        Assert.AreEqual(0, emitted.GroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void SingleStroke_InAnOpacityLayer_AppliesTheOpacityToTheStrokeInline()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.25f));
        builder.StrokePath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).ToPath()),
            builder.AddStroke(new StrokeStyle(1f)),
            builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build(), colorAlpha: true);

        Assert.AreEqual(Flip + "0 0 1 RG\n/GS1 gs\n0 0 m\n10 0 l\nS\n", emitted.Content);
        Assert.AreEqual("<</Type/ExtGState/CA 0.25>>", emitted.Objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-092")]
    public void SingleFill_InsideTransformAndClipScopesOfTheLayer_StillCountsAsOneCommand()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        builder.PushTransform(Matrix3x2.CreateTranslation(5, 5));
        FillRed(builder);
        builder.PopTransform();
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build(), colorAlpha: true);

        Assert.AreEqual(Flip + "q\n1 0 0 1 5 5 cm\n1 0 0 rg\n/GS1 gs\n10 10 30 20 re\nf\nQ\n", emitted.Content);
        Assert.AreEqual(0, emitted.GroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void SingleFill_IsAGroup_WhenTheContentWriterCannotApplyColorAlpha()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build(), colorAlpha: false);

        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n", emitted.Content);
        Assert.AreEqual(1, emitted.GroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void SingleFill_WithABlendMode_IsAGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f, BlendMode.Overlay));
        FillRed(builder);
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build(), colorAlpha: true);

        Assert.AreEqual(1, emitted.GroupCount);
        Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.5/BM/Overlay>>", emitted.Objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void TwoPaintingCommands_AreAGroup_EvenWhenColorAlphaIsApplied()
    {
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(0.5f)), colorAlpha: true);

        // One group: the overlap of the two fills is composited once, then the group is blended at 0.5.
        Assert.AreEqual(1, emitted.GroupCount);
        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n", emitted.Content);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void FillAndStrokeOfOneShape_AreAGroup_NotTwoInlineAlphas()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PathId path = builder.AddPath(Rect(10, 10, 30, 20));
        builder.PushLayer(new LayerParams(0.5f));
        builder.FillPath(path, builder.AddPaint(new SolidPaint(s_red)));
        builder.StrokePath(path, builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build(), colorAlpha: true);

        Assert.AreEqual(1, emitted.GroupCount);

        // The group content is opaque, so the fill and the stroke are merged into one B operation inside it.
        Assert.Contains("10 10 30 20 re\nB\n", emitted.Form(0));
    }

    // The clip around the group ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-095")]
    [Requirement("SR-PDF-023")]
    public void LayerClip_IsAppliedAroundTheInvocation_NotInsideTheGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PathId clip = builder.AddPath(Rect(0, 0, 10, 10));
        builder.PushLayer(new LayerParams(0.5f, clipPathId: clip));
        FillRed(builder);
        FillBlue(builder);
        builder.PopLayer();
        FillRed(builder);

        Emitted emitted = Emit(builder.Build());

        // q clip gs Do Q: the clip scope is the q of the invocation, and the opacity state does not leak past the Q.
        Assert.AreEqual(Flip + "q\n0 0 10 10 re\nW\nn\n/GS1 gs\n/X1 Do\nQ\n" + RedRect, emitted.Content);
        Assert.DoesNotContain("\nW\n", emitted.Form(0).Split("stream\n")[1]);
        Assert.Contains("/BBox[10 10 50 35]", emitted.Form(0));
    }

    [TestMethod]
    [Requirement("FR-PDF-095")]
    public void ClippedLayerThatNeedsNoState_IsAClipAndABareDo()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PathId clip = builder.AddPath(Rect(0, 0, 10, 10));
        builder.PushLayer(new LayerParams(1f, BlendMode.Normal, isolated: true, clipPathId: clip));
        FillRed(builder);
        builder.PushLayer(new LayerParams(1f, BlendMode.Darken));
        FillBlue(builder);
        builder.PopLayer();
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        Assert.AreEqual(Flip + "q\n0 0 10 10 re\nW\nn\n/X1 Do\nQ\n", emitted.Content);
    }

    [TestMethod]
    [Requirement("FR-PDF-095")]
    public void ClippedLayerWrittenInPlace_KeepsItsClipScope()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PathId clip = builder.AddPath(Rect(0, 0, 10, 10));
        builder.PushLayer(new LayerParams(1f, clipPathId: clip));
        FillRed(builder);
        builder.PopLayer();

        Assert.AreEqual(Flip + "q\n0 0 10 10 re\nW\nn\n" + RedRect + "Q\n", Emit(builder.Build()).Content);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void LayerInsideTransform_IsInvokedUnderTheTransform_AndTheContentStaysInItsSpace()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushTransform(Matrix3x2.CreateTranslation(100, 0));
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        FillBlue(builder);
        builder.PopLayer();
        builder.PopTransform();

        Emitted emitted = Emit(builder.Build());

        Assert.AreEqual(Flip + "q\n1 0 0 1 100 0 cm\nq\n/GS1 gs\n/X1 Do\nQ\nQ\n", emitted.Content);
        Assert.Contains("stream\n" + RedRect + BlueRect, emitted.Form(0));
        Assert.Contains("/BBox[10 10 50 35]", emitted.Form(0));
    }

    // Bounds -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-091")]
    [Requirement("SR-PDF-060")]
    public void BoundsHint_InPageSpace_CutsTheBoxDownInTheSpaceOfTheGroup()
    {
        // Under a translation of 100 in x, the hint (105, 5, 20, 20) in page space is (5, 5, 20, 20) in the space of the content. The fills
        // reach x 10 to 50 and y 10 to 35, so the box is x 10 to 25 and y 10 to 25.
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushTransform(Matrix3x2.CreateTranslation(100, 0));
        builder.PushLayer(new LayerParams(0.5f, bounds: new RectangleF(105, 5, 20, 20)));
        FillRed(builder);
        FillBlue(builder);
        builder.PopLayer();
        builder.PopTransform();

        Assert.Contains("/BBox[10 10 25 25]", Emit(builder.Build()).Form(0));
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void BoundsHint_ThatIsLargerThanTheContent_LeavesTheComputedBox()
    {
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(0.5f, bounds: new RectangleF(0, 0, 200, 100))));

        Assert.Contains("/BBox[10 10 50 35]", emitted.Form(0));
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void BoundsHint_ThatMissesTheContent_DrawsNothing()
    {
        Emitted emitted = Emit(TwoFillsInLayer(new LayerParams(0.5f, bounds: new RectangleF(150, 50, 10, 10))));

        Assert.AreEqual(Flip, emitted.Content);
        Assert.AreEqual(0, emitted.Objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void Box_IsRoundedOutwardToOneTenThousandth()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        builder.FillPath(builder.AddPath(Rect(10.00004f, 10.00004f, 30f, 20f)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20f, 15f, 30.00004f, 20f)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();

        // 10.00004 is below 10.0001 and floors to 10; 50.00004 ceils to 50.0001. (The floats hold 10.00004 as 10.0000400543.)
        Assert.Contains("/BBox[10 10 50.0001 35]", Emit(builder.Build()).Form(0));
    }

    // Graphics state inside the group ----------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void GroupContent_StartsWithOpacityOne_SoOpaqueColorsNeedNoExtGState()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 1, 0.5f))));
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build(), colorAlpha: true);

        // The page names the layer state (3), the group is 4, the state of the blue fill (5) is written while its content is built. The red
        // fill needs none because section 11.6.6 resets the opacities, the blue one sets /ca 0.5 in the group's own resources.
        Assert.AreEqual("<</Type/ExtGState/ca 0.5>>", emitted.Objects[5]);
        Assert.Contains("/Resources<</ExtGState<</GS1 5 0 R>>>>", emitted.Form(0));
        Assert.Contains("stream\n" + RedRect + "0 0 1 rg\n/GS1 gs\n20 15 30 20 re\nf\n\nendstream", emitted.Form(0));
        Assert.AreEqual(0, emitted.Resources.GetCount(PdfResourceKind.Font));
        Assert.IsFalse(emitted.Resources.TryGetName(PdfResourceKind.ExtGState, 5, out _), "The group's ExtGState belongs to the group's resources, not the page's.");
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void NestedLayers_AreNestedGroups_EachWithItsOwnResources()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        builder.PushLayer(new LayerParams(0.25f));
        FillBlue(builder);
        FillBlue(builder);
        builder.PopLayer();
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        // Outer: state 3, group 4 allocated; inner: state 5, group 6 written; then the outer group stream.
        Assert.AreEqual("3,5,6,4", string.Join(',', emitted.Objects.Order));
        Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.5>>", emitted.Objects[3]);
        Assert.AreEqual("<</Type/ExtGState/CA 0.25/ca 0.25>>", emitted.Objects[5]);
        Assert.Contains("/Resources<</XObject<</X1 6 0 R>>/ExtGState<</GS1 5 0 R>>>>", emitted.Objects[4]);
        Assert.Contains("stream\n" + RedRect + "q\n/GS1 gs\n/X1 Do\nQ\n\nendstream", emitted.Objects[4]);
        Assert.AreEqual(2, emitted.GroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void TagsAndArtifacts_InsideALayer_DrawNothingAndDoNotBreakTheGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f));
        builder.BeginArtifact(ArtifactKind.Layout);
        FillRed(builder);
        builder.EndArtifact();
        builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Sect)));
        FillBlue(builder);
        builder.EndTag();
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        Assert.Contains("stream\n" + RedRect + BlueRect + "\nendstream", emitted.Form(0));
    }

    // Layers that cannot be written yet ----------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void CompositeOperator_NamesTheRasterIslandTask()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(1f, composite: CompositeOperator.Xor));
        FillRed(builder);
        builder.PopLayer();

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder.Build()));
        Assert.Contains("T27.05.05", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-096")]
    public void Effects_NameTheRasterIslandTask()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create([new BlurEffect(2f, growBounds: true)])));
        FillRed(builder);
        builder.PopLayer();

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder.Build()));
        Assert.Contains("T27.05.05", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void TransparentLayer_InPdfA1_NamesTheFlatteningTask_AndOpaqueLayersStillWork()
    {
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(TwoFillsInLayer(new LayerParams(0.5f)), pdfAPart: 1));
        Assert.Contains("PDF/A-1", exception.Message);
        Assert.Contains("T27.15.03", exception.Message);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => Emit(TwoFillsInLayer(new LayerParams(1f, BlendMode.Multiply)), pdfAPart: 1));

        Assert.AreEqual(Flip + RedRect + BlueRect, Emit(TwoFillsInLayer(new LayerParams(1f)), pdfAPart: 1).Content);

        // Every other part keeps transparency (FR-PDF-294).
        Assert.AreEqual(1, Emit(TwoFillsInLayer(new LayerParams(0.5f)), pdfAPart: 2).GroupCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void SoftMask_WithoutItsWriter_NamesTheSoftMaskTask()
    {
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(LayerWithMask()));
        Assert.Contains("T27.05.03", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    [Requirement("FR-PDF-094")]
    public void SoftMask_IsWrittenByTheSeam_AndNamedByTheExtGState()
    {
        SoftMask? seen = null;
        int seenDepth = -1;
        Emitted emitted = Emit(
            LayerWithMask(),
            configure: (layers, objects) => layers.SoftMasks = (page, mask, depth, ct) =>
            {
                seen = mask;
                seenDepth = depth;
                int number = objects.AllocateObjectNumber();
                objects.WriteObject(number, 0, static (values, _) =>
                {
                    values.BeginDictionary();
                    values.WriteName("Type"u8);
                    values.WriteName("Mask"u8);
                    values.EndDictionary();
                });
                return ExtGStateSoftMask.Of(number);
            });

        // The mask is first referenced by the ExtGState, so it comes first (3), then the ExtGState (4) and the group (5).
        Assert.IsNotNull(seen);
        Assert.AreEqual(SoftMaskKind.Alpha, seen.Kind);
        Assert.AreEqual(1, seenDepth);
        Assert.AreEqual("<</Type/Mask>>", emitted.Objects[3]);
        Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.5/SMask 3 0 R>>", emitted.Objects[4]);
        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n", emitted.Content);
    }

    [TestMethod]
    [Requirement("FR-PDF-095")]
    public void GroupBeyondTheSaveLimit_NamesTheNestingFallbackTask()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushClip(builder.AddPath(Rect(0, 0, 100, 100)));
        builder.PushLayer(new LayerParams(0.5f));
        FillRed(builder);
        FillBlue(builder);
        builder.PopLayer();
        builder.PopClip();

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(
            () => Emit(builder.Build(), settings: new PdfContentWriterSettings { OneOperatorPerLine = true, MaxSaveDepth = 1 }));
        Assert.Contains("T27.15.04", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void Classify_ReturnsTheTreatmentOfEachKindOfLayer()
    {
        DisplayListBuilder builder = new(s_pageSize);
        FillRed(builder);
        DisplayList page = builder.Build();
        _ = WrittenObjects.Capture(objects =>
        {
            using PdfStreamWriter streams = new(objects);
            LayerWriter layers = new(objects, streams, s_lines, PdfStreamFilter.None, new ExtGStateRegistry(objects));

            Assert.AreEqual(LayerTreatment.Invisible, layers.Classify(page, new LayerParams(0f), page.Commands, page.Payloads, canScaleColorAlpha: true));
            Assert.AreEqual(LayerTreatment.Inline, layers.Classify(page, new LayerParams(1f), page.Commands, page.Payloads, canScaleColorAlpha: true));
            Assert.AreEqual(LayerTreatment.Inline, layers.Classify(page, new LayerParams(0.5f), [], page.Payloads, canScaleColorAlpha: true));
            Assert.AreEqual(LayerTreatment.ScaledInline, layers.Classify(page, new LayerParams(0.5f), page.Commands, page.Payloads, canScaleColorAlpha: true));
            Assert.AreEqual(LayerTreatment.Group, layers.Classify(page, new LayerParams(0.5f), page.Commands, page.Payloads, canScaleColorAlpha: false));
            Assert.AreEqual(LayerTreatment.Group, layers.Classify(page, new LayerParams(0.5f, BlendMode.Hue), page.Commands, page.Payloads, canScaleColorAlpha: true));
        });
    }

    // Determinism and the whole pipeline -------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void Output_IsDeterministic()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(0.5f, isolated: true));
        FillRed(builder);
        builder.PushLayer(new LayerParams(0.75f, BlendMode.Multiply));
        FillBlue(builder);
        FillBlue(builder);
        builder.PopLayer();
        builder.PopLayer();
        DisplayList page = builder.Build();

        Emitted first = Emit(page);
        Emitted second = Emit(page);

        Assert.AreEqual(first.Content, second.Content);
        CollectionAssert.AreEqual(first.Objects.Order.ToArray(), second.Objects.Order.ToArray());
        foreach (int number in first.Objects.Order)
        {
            Assert.AreEqual(first.Objects[number], second.Objects[number]);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    [Requirement("SR-PDF-023")]
    public void DocumentWriter_ExportsALayerAsAGroupWithItsExtGState()
    {
        byte[] file = ExportedPdf.Export([TwoFillsInLayer(new LayerParams(0.5f))], ExportedPdf.PlainClassic);

        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n", ExportedPdf.ContentStreams(file).Single());
        string text = ExportedPdf.Latin1(file);
        Assert.Contains("<</Type/ExtGState/CA 0.5/ca 0.5>>", text);
        (int Number, string Dictionary, byte[] Data) group = ExportedPdf.TopLevelStreams(file).Single(static s => s.Dictionary.Contains("/Subtype/Form", StringComparison.Ordinal));
        Assert.Contains("/BBox[10 10 50 35]" + GroupKeys, group.Dictionary);
        Assert.AreEqual(RedRect + BlueRect, Encoding.ASCII.GetString(group.Data));

        // Compressed and packed files carry the same group.
        byte[] packed = ExportedPdf.Export([TwoFillsInLayer(new LayerParams(0.5f))], ExportedPdf.Packed);
        Assert.AreEqual(1, ExportedPdf.TopLevelStreams(packed).Count(static s => s.Dictionary.Contains("/Subtype/Form", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-091")]
    public void DocumentWriter_ExportsLayersInsideASharedSubList()
    {
        // A sub-list drawn twice is a Form XObject; the layer in it is a group of that Form XObject, named in the resources of the Form XObject.
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(new LayerParams(0.5f));
        sub.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        sub.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        sub.PopLayer();
        SubListId id = sub.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id, Matrix3x2.CreateTranslation(100, 0));

        byte[] file = ExportedPdf.Export([builder.Build()], ExportedPdf.PlainClassic);

        List<(int Number, string Dictionary, byte[] Data)> forms = [.. ExportedPdf.TopLevelStreams(file).Where(static s => s.Dictionary.Contains("/Subtype/Form", StringComparison.Ordinal))];
        Assert.HasCount(2, forms);
        Assert.AreEqual(1, forms.Count(static f => f.Dictionary.Contains("/Group<<", StringComparison.Ordinal)));
        Assert.AreEqual(1, forms.Count(static f => Encoding.ASCII.GetString(f.Data).Contains("/GS1 gs", StringComparison.Ordinal)));
    }

    private static DisplayList LayerWithMask()
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Rect(0, 0, 100, 50)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 0.5f))));
        SubListId mask = sub.EndSubList();
        builder.PushLayer(new LayerParams(0.5f, mask: SoftMask.CreateAlpha(mask)));
        FillRed(builder);
        FillBlue(builder);
        builder.PopLayer();
        return builder.Build();
    }
}
