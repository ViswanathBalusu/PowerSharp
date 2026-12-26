// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Transparency;

/// <summary>
/// Tests of the soft masks of layers (T27.05.03, spec 27 FR-PDF-094, RR-PDF-008): the soft-mask dictionary, the transparency group of the mask
/// sub-list, the backdrop color and the transfer function of luminosity and alpha masks, the numbering of the objects, the sharing of equal
/// masks and the coordinate system of the mask. The expected texts are worked out by hand from ISO 32000-2 section 11.6.5.2 (Table 144 for
/// the soft-mask dictionary), section 11.6.6 (Table 147 for the group) and section 7.10.2 (Table 38 for the sampled function), and from
/// the display list of each scene; the objects are read back with <see cref="WrittenObjects"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SoftMaskWriterTests
{
    private const string Flip = "1 0 0 -1 0 100 cm\n";
    private const string RedRect = "1 0 0 rg\n10 10 30 20 re\nf\n";
    private const string BlueRect = "0 0 1 rg\n20 15 30 20 re\nf\n";

    private static readonly SizeF s_pageSize = new(200, 100);
    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };
    private static readonly ColorF s_red = new(1, 0, 0, 1);
    private static readonly ColorF s_blue = new(0, 0, 1, 1);

    private sealed record Emitted(string Content, WrittenObjects Objects, PdfResourceScope Resources, int MaskCount);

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

    // The sub-list of a mask: one opaque gray fill of the rectangle (10, 10, 30, 20).
    private static SubListId GrayMask(DisplayListBuilder builder, float gray = 0.5f)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(new ColorF(gray, gray, gray, 1))));
        return sub.EndSubList();
    }

    // Two overlapping fills inside a layer with the mask that makeMask builds from the sub-list.
    private static DisplayList MaskedLayer(Func<SubListId, SoftMask> makeMask, float opacity = 1f)
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId mask = GrayMask(builder);
        builder.PushLayer(new LayerParams(opacity, mask: makeMask(mask)));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();
        return builder.Build();
    }

    private static Emitted Emit(DisplayList page, Action<PdfObjectWriter, SoftMaskWriter>? configure = null, PdfStreamFilter filter = PdfStreamFilter.None)
    {
        string content = string.Empty;
        PdfResourceScope scope = new();
        int masks = 0;
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            ExtGStateRegistry states = new(writer);
            LayerWriter layers = new(writer, streams, s_lines, filter, states);
            SoftMaskWriter softMasks = new(writer, streams, s_lines, filter) { Layers = layers };
            layers.SoftMasks = softMasks.Write;
            configure?.Invoke(writer, softMasks);
            using PooledBufferWriter output = new(initialCapacity: 1);
            PdfContentWriter pageWriter = new(output, s_lines);
            PdfPageEmitter emitter = new(pageWriter, scope, layers: layers);
            emitter.EmitPage(page);
            content = Encoding.ASCII.GetString(output.WrittenSpan);
            masks = softMasks.MaskCount;
        });
        return new Emitted(content, objects, scope, masks);
    }

    // The data between "stream" and "endstream" of an object body, as Latin-1 characters.
    private static string StreamData(string body)
    {
        int start = body.IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;
        int end = body.LastIndexOf("\nendstream", StringComparison.Ordinal);
        return body[start..end];
    }

    // The dictionary of an alpha mask --------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void AlphaMask_IsADictionaryWithAGroupOfTheMaskSubList()
    {
        Emitted emitted = Emit(MaskedLayer(static id => SoftMask.CreateAlpha(id)));

        // Numbered in the order the objects are first referred to: the mask dictionary (named by the ExtGState), its group, the ExtGState, the
        // layer group. They are written as soon as they are complete, so the group comes before the dictionary that names it.
        Assert.AreEqual("4,3,5,6", string.Join(',', emitted.Objects.Order));
        Assert.AreEqual("<</Type/Mask/S/Alpha/G 4 0 R>>", emitted.Objects[3]);
        Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1/SMask 3 0 R>>", emitted.Objects[5]);
        Assert.AreEqual(Flip + "q\n/GS1 gs\n/X1 Do\nQ\n", emitted.Content);

        // The group of Table 147 without a color space (an alpha mask uses the alpha of the group), isolated, never a knockout group. The mask
        // sub-list is its content, and the box is the extent of its one fill.
        string group = emitted.Objects[4];
        Assert.StartsWith("<</Type/XObject/Subtype/Form/BBox[10 10 40 30]/Group<</S/Transparency/I true/K false>>/Resources<<>>", group);
        Assert.AreEqual("0.5 0.5 0.5 rg\n10 10 30 20 re\nf\n", StreamData(group));
        Assert.DoesNotContain("/Matrix", group);
        Assert.AreEqual(1, emitted.MaskCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void AlphaMask_NeverWritesABackdropColor()
    {
        Emitted emitted = Emit(MaskedLayer(static id => SoftMask.CreateAlpha(id)));

        Assert.DoesNotContain("/BC", emitted.Objects[3]);
        Assert.DoesNotContain("/CS", emitted.Objects[4]);
    }

    // The dictionary of a luminosity mask -----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    [Requirement("RR-PDF-008")]
    public void LuminosityMask_HasADeviceRgbGroup_AndNoBackdropForBlack()
    {
        Emitted emitted = Emit(MaskedLayer(static id => SoftMask.CreateLuminosity(id)));

        Assert.AreEqual("4,3,5,6", string.Join(',', emitted.Objects.Order));
        Assert.AreEqual("<</Type/Mask/S/Luminosity/G 4 0 R>>", emitted.Objects[3]);
        Assert.StartsWith("<</Type/XObject/Subtype/Form/BBox[10 10 40 30]/Group<</S/Transparency/I true/K false/CS/DeviceRGB>>/Resources<<>>", emitted.Objects[4]);
        Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1/SMask 3 0 R>>", emitted.Objects[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void LuminosityMask_WithAnOpaqueBackdrop_WritesItAsBc()
    {
        // The backdrop (1, 0.5, 0.25) has the luminance (54 + 183 x 0.5 + 19 x 0.25) / 256 = 0.5869, and /BC is that gray in the DeviceRGB of the group.
        Emitted emitted = Emit(MaskedLayer(static id => SoftMask.CreateLuminosity(id, new ColorF(1f, 0.5f, 0.25f, 1f))));

        Assert.AreEqual("<</Type/Mask/S/Luminosity/G 4 0 R/BC[0.5869 0.5869 0.5869]>>", emitted.Objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    [Requirement("RR-PDF-008")]
    public void LuminosityMask_WithATranslucentBackdrop_WritesTheBackdropTimesItsAlpha()
    {
        // The raster backend composites the sub-list on the backdrop premultiplied by its alpha and takes the luminance of the result. The
        // luminosity is linear in the channels, so the same mask is the PDF mask over the gray of the opaque backdrop (1 x 0.5, 0.5 x 0.5, 0.25 x 0.5):
        // (54 x 0.5 + 183 x 0.25 + 19 x 0.125) / 256 = 0.29346.
        Emitted emitted = Emit(MaskedLayer(static id => SoftMask.CreateLuminosity(id, new ColorF(1f, 0.5f, 0.25f, 0.5f))));

        Assert.AreEqual("<</Type/Mask/S/Luminosity/G 4 0 R/BC[0.2935 0.2935 0.2935]>>", emitted.Objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void LuminosityMask_WithATransparentBackdrop_IsTheSameAsBlack()
    {
        // A backdrop that is transparent adds nothing to the sub-list: black at the default of the entry.
        Emitted emitted = Emit(MaskedLayer(static id => SoftMask.CreateLuminosity(id, new ColorF(1f, 1f, 1f, 0f))));

        Assert.AreEqual("<</Type/Mask/S/Luminosity/G 4 0 R>>", emitted.Objects[3]);
    }

    // The luminance of BT.709 -------------------------------------------------------------------------------------------------------------

    // The content of the mask group of a page whose mask sub-list fills the rectangle (10, 10, 30, 20) with a paint.
    private static Emitted EmitPainted(Paint paint, bool luminosity = true)
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(paint));
        SubListId mask = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: luminosity ? SoftMask.CreateLuminosity(mask) : SoftMask.CreateAlpha(mask)));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();
        return Emit(builder.Build());
    }

    [TestMethod]
    [Requirement("RR-PDF-008")]
    [DataRow(1f, 0f, 0f, 54)]
    [DataRow(0f, 1f, 0f, 183)]
    [DataRow(0f, 0f, 1f, 19)]
    [DataRow(1f, 1f, 0f, 237)]
    [DataRow(0f, 1f, 1f, 202)]
    [DataRow(1f, 0f, 1f, 73)]
    public void LuminosityMask_WritesASaturatedColorAsTheGrayOfTheRasterBackend(float red, float green, float blue, int weight)
    {
        Emitted emitted = EmitPainted(new SolidPaint(new ColorF(red, green, blue, 1)));

        string[] operands = StreamData(emitted.Objects[4]).Split('\n')[0].Split(' ');
        Assert.HasCount(4, operands);
        Assert.AreEqual("rg", operands[3]);
        Assert.AreEqual(operands[0], operands[1]);
        Assert.AreEqual(operands[0], operands[2]);

        // Y = (54 R + 183 G + 19 B) / 256 (spec 25 section 6.4), and a viewer gives 0.30 Y + 0.59 Y + 0.11 Y = Y back.
        double gray = double.Parse(operands[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual(weight / 256.0, gray, 0.0001);
        Assert.AreEqual(((weight * 255) + 128) >> 8, (int)Math.Round(gray * 255));
    }

    [TestMethod]
    [Requirement("RR-PDF-008")]
    public void AlphaMask_KeepsItsColors()
    {
        // Only the alpha of the content counts, so nothing is converted.
        Assert.AreEqual(RedRect, StreamData(EmitPainted(new SolidPaint(s_red), luminosity: false).Objects[4]));
    }

    [TestMethod]
    [Requirement("RR-PDF-008")]
    [DataRow(GradientSpace.Srgb, AlphaInterpolation.Straight)]
    [DataRow(GradientSpace.Srgb, AlphaInterpolation.Premultiplied)]
    [DataRow(GradientSpace.LinearSrgb, AlphaInterpolation.Straight)]
    [DataRow(GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied)]
    public void Gradient_InGrays_HasTheLuminanceOfTheColorsEverywhere(GradientSpace space, AlphaInterpolation alpha)
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)),
            new GradientStop(0.4f, new ColorF(0f, 0.8f, 0.2f, 0.25f)),
            new GradientStop(0.7f, new ColorF(0f, 0f, 1f, 0f)),
            new GradientStop(1f, new ColorF(1f, 1f, 0f, 1f)),
        ]);
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Rect(0, 0, 200, 4)), builder.AddPaint(new LinearGradientPaint(new PointF(0, 0), new PointF(200, 0), stops, ExtendMode.Pad, space, alpha)));
        SubListId mask = sub.EndSubList();
        builder.DrawList(mask, Matrix3x2.Identity);
        DisplayList page = builder.Build();

        (DisplayList gray, SubListId content) = MaskLuminance.Convert(page, mask);

        // The pixels are premultiplied, as those that the raster backend takes the luminance of.
        byte[] colors = DrawRow(page, mask);
        byte[] grays = DrawRow(gray, content);
        for (int i = 0; i < colors.Length; i += 4)
        {
            Assert.AreEqual(((54 * colors[i]) + (183 * colors[i + 1]) + (19 * colors[i + 2])) / 256.0, grays[i], 1.5, $"pixel {i / 4}");
            Assert.AreEqual(grays[i], grays[i + 1]);
            Assert.AreEqual(grays[i], grays[i + 2]);
            Assert.AreEqual(colors[i + 3], grays[i + 3], 1.0, $"alpha of pixel {i / 4}");
        }
    }

    // One row of pixels of a sub-list that fills the top of the page, at 4 pixels per point.
    private static byte[] DrawRow(DisplayList page, SubListId content)
    {
        using RasterIsland island = new ManagedRasterBackend().Render(IslandRequest.ForSubList(page, content, new RectangleF(0, 0, 200, 4), 288), CancellationToken.None);
        return island.Image.Pixels.Slice(8 * island.Image.Stride, 4 * island.PixelSize.Width).ToArray();
    }

    [TestMethod]
    [Requirement("RR-PDF-008")]
    public void Pictures_OfAMask_GetTheGrayEffect_AlsoInNestedContent()
    {
        DisplayListBuilder builder = new(s_pageSize);
        ImageId picture = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("mask"u8), ImageFormat.Png, new Size2I(4, 4), 96f, 96f));
        DisplayListBuilder inner = builder.BeginSubList();
        inner.DrawImage(picture, Matrix3x2.CreateScale(10), new RectangleF(0, 0, 1, 1));
        SubListId nested = inner.EndSubList();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.DrawList(nested, Matrix3x2.Identity);
        SubListId mask = sub.EndSubList();
        builder.DrawList(mask, Matrix3x2.Identity);

        (DisplayList page, SubListId content) = MaskLuminance.Convert(builder.Build(), mask);

        SubList drawn = page.Resources.SubLists[page.Resources.SubLists[content].Commands[0].AsDrawList(page.Resources.SubLists[content].Payloads).SubList];
        var image = (ImageResource)page.Resources[drawn.Commands[0].AsDrawImage(drawn.Payloads).Image];
        Assert.IsInstanceOfType<GrayscaleEffect>(image.Effects.Single());
    }

    [TestMethod]
    [Requirement("RR-PDF-008")]
    public void ContentWithoutColors_IsNotCopied()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId mask = GrayMask(builder);
        builder.DrawList(mask, Matrix3x2.Identity);
        DisplayList page = builder.Build();

        (DisplayList same, SubListId content) = MaskLuminance.Convert(page, mask);

        Assert.AreSame(page, same);
        Assert.AreEqual(mask, content);
    }

    // The transfer function ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void TransferTable_BecomesASampledFunctionOf256EightBitSamples()
    {
        byte[] inverted = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < inverted.Length; i++)
        {
            inverted[i] = (byte)(255 - i);
        }

        Emitted emitted = Emit(MaskedLayer(id => SoftMask.CreateAlpha(id, inverted)));

        // Dictionary 3, group 4, function 5; the function is written after the group and before the dictionary that names it.
        Assert.AreEqual("4,5,3,6,7", string.Join(',', emitted.Objects.Order));
        Assert.AreEqual("<</Type/Mask/S/Alpha/G 4 0 R/TR 5 0 R>>", emitted.Objects[3]);
        string function = emitted.Objects[5];
        Assert.StartsWith("<</FunctionType 0/Domain[0 1]/Range[0 1]/Size[256]/BitsPerSample 8/Length 256>>", function);

        // The sample i is the 8-bit output for the input i / 255, which is how the raster backend maps a mask value.
        Assert.AreEqual(Encoding.Latin1.GetString(inverted), StreamData(function));
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void TransferTable_OnALuminosityMask_IsWrittenWithTheBackdrop()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        Array.Fill(table, (byte)128);

        Emitted emitted = Emit(MaskedLayer(id => SoftMask.CreateLuminosity(id, new ColorF(0.5f, 0.5f, 0.5f, 1f), table)));

        Assert.AreEqual("<</Type/Mask/S/Luminosity/G 4 0 R/BC[0.5 0.5 0.5]/TR 5 0 R>>", emitted.Objects[3]);
        Assert.AreEqual(new string((char)128, 256), StreamData(emitted.Objects[5]));
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void IdentityTransferTable_IsTheSameAsNone()
    {
        byte[] identity = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < identity.Length; i++)
        {
            identity[i] = (byte)i;
        }

        Emitted emitted = Emit(MaskedLayer(id => SoftMask.CreateAlpha(id, identity)));

        Assert.AreEqual("<</Type/Mask/S/Alpha/G 4 0 R>>", emitted.Objects[3]);
        Assert.AreEqual("4,3,5,6", string.Join(',', emitted.Objects.Order));
    }

    // Numbering and sharing ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void EqualMasks_AreOneObject_AcrossLayers()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId mask = GrayMask(builder);
        foreach (float opacity in new[] { 1f, 0.5f, 1f })
        {
            builder.PushLayer(new LayerParams(opacity, mask: SoftMask.CreateAlpha(mask)));
            builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
            builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
            builder.PopLayer();
        }

        Emitted emitted = Emit(builder.Build());

        // One mask (3) and its group (4). The layers with opacity 1 share an ExtGState (5), the one with 0.5 has another (7) that names the same mask.
        Assert.AreEqual(1, emitted.MaskCount);
        Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1/SMask 3 0 R>>", emitted.Objects[5]);
        Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.5/SMask 3 0 R>>", emitted.Objects[7]);
        Assert.AreEqual(2, emitted.Resources.GetCount(PdfResourceKind.ExtGState));
        Assert.AreEqual(3, emitted.Resources.GetCount(PdfResourceKind.Form));
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void MasksThatDifferInKindBackdropOrTable_AreDifferentObjects()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        DisplayListBuilder builder = new(s_pageSize);
        SubListId sub = GrayMask(builder);
        SoftMask[] masks =
        [
            SoftMask.CreateAlpha(sub),
            SoftMask.CreateLuminosity(sub),
            SoftMask.CreateLuminosity(sub, new ColorF(1, 1, 1, 1)),
            SoftMask.CreateAlpha(sub, table),
        ];
        foreach (SoftMask mask in masks)
        {
            builder.PushLayer(new LayerParams(1f, mask: mask));
            builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
            builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
            builder.PopLayer();
        }

        Emitted emitted = Emit(builder.Build());

        Assert.AreEqual(4, emitted.MaskCount);
        int[] numbers = [.. emitted.Objects.Order.Where(n => emitted.Objects[n].StartsWith("<</Type/Mask", StringComparison.Ordinal))];
        Assert.HasCount(4, numbers);
        Assert.HasCount(4, numbers.Distinct());
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void EqualTransferTables_ShareOneFunction()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        Array.Fill(table, (byte)7);
        DisplayListBuilder builder = new(s_pageSize);
        SubListId sub = GrayMask(builder);
        foreach (SoftMask mask in new[] { SoftMask.CreateAlpha(sub, table), SoftMask.CreateLuminosity(sub, new ColorF(0, 0, 0, 1), table) })
        {
            builder.PushLayer(new LayerParams(1f, mask: mask));
            builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
            builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
            builder.PopLayer();
        }

        Emitted emitted = Emit(builder.Build());

        Assert.AreEqual(1, emitted.Objects.Order.Count(n => emitted.Objects[n].StartsWith("<</FunctionType 0", StringComparison.Ordinal)));
        Assert.AreEqual(2, emitted.MaskCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void MaskWithALayerInIt_NumbersTheMaskFirst_AndNamesTheNestedGroupInTheMaskGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(new LayerParams(0.5f));
        sub.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 1))));
        sub.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 1))));
        sub.PopLayer();
        SubListId mask = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(mask)));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        // Mask 3, its group 4, then the content of the group: the ExtGState 5 and the group 6 of the nested layer, which are written first;
        // then the mask group 4, the mask 3, the ExtGState 7 of the layer and its group 8.
        Assert.AreEqual("5,6,4,3,7,8", string.Join(',', emitted.Objects.Order));
        Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.5>>", emitted.Objects[5]);
        Assert.Contains("/Resources<</XObject<</X1 6 0 R>>/ExtGState<</GS1 5 0 R>>>>", emitted.Objects[4]);
        Assert.AreEqual("q\n/GS1 gs\n/X1 Do\nQ\n", StreamData(emitted.Objects[4]));
        Assert.Contains("/BBox[10 10 50 35]", emitted.Objects[4]);
        Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1/SMask 3 0 R>>", emitted.Objects[7]);
    }

    // The coordinate system and the box ------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void Mask_IsInTheSpaceWhereTheExtGStateIsApplied_WithoutAMatrix()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId mask = GrayMask(builder);
        builder.PushTransform(Matrix3x2.CreateTranslation(100, 0));
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(mask)));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();
        builder.PopTransform();

        Emitted emitted = Emit(builder.Build());

        // gs is applied under the translation, so the mask (whose group has no /Matrix) is translated with the layer content: both are in the
        // space of the commands that draw the layer, as the display list defines the mask (spec 03 section 4.5).
        Assert.AreEqual(Flip + "q\n1 0 0 1 100 0 cm\nq\n/GS1 gs\n/X1 Do\nQ\nQ\n", emitted.Content);
        Assert.DoesNotContain("/Matrix", emitted.Objects[4]);
        Assert.Contains("/BBox[10 10 40 30]", emitted.Objects[4]);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void MaskSubListThatPaintsNothing_HasAnEmptyBox()
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        SubListId mask = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(mask)));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();

        Emitted emitted = Emit(builder.Build());

        // An alpha mask of nothing is alpha 0 everywhere, which hides the layer; the group is there and has no extent.
        Assert.Contains("/BBox[0 0 0 0]", emitted.Objects[4]);
        Assert.AreEqual(string.Empty, StreamData(emitted.Objects[4]));
        Assert.AreEqual("<</Type/Mask/S/Alpha/G 4 0 R>>", emitted.Objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void Box_IsRoundedOutwardToOneTenThousandth()
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Rect(10.00004f, 10f, 30f, 20.00004f)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
        SubListId mask = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(mask)));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();

        // The x extent is 10.00004 to about 40.00004: the left edge floors to 10 and the right edge ceils to 40.0001; the y extent is 10 to
        // about 30.00004, which ceils to 30.0001.
        Assert.Contains("/BBox[10 10 40.0001 30.0001]", Emit(builder.Build()).Objects[4]);
    }

    // Filters and encryption of the streams -----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void CompressedMaskContent_IsFlateEncoded_LikeLayerContent()
    {
        Emitted emitted = Emit(MaskedLayer(static id => SoftMask.CreateAlpha(id)), filter: PdfStreamFilter.Flate);

        Assert.Contains("/Filter/FlateDecode", emitted.Objects[4]);
    }

    // Limits and damaged input -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void NestingBeyondTheLimit_IsRefused()
    {
        DisplayList page = MaskedLayer(static id => SoftMask.CreateAlpha(id));
        var mask = SoftMask.CreateAlpha(new SubListId(0));
        _ = WrittenObjects.Capture(objects =>
        {
            using PdfStreamWriter streams = new(objects);
            SoftMaskWriter writer = new(objects, streams, s_lines, PdfStreamFilter.None);

            _ = Assert.ThrowsExactly<ArgumentException>(() => writer.Write(page, mask, PdfPageEmitter.MaxSubListDepth + 1, default));
            Assert.AreEqual(0, writer.MaskCount);
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void OpenObject_IsRefused()
    {
        DisplayList page = MaskedLayer(static id => SoftMask.CreateAlpha(id));
        var mask = SoftMask.CreateAlpha(new SubListId(0));
        _ = WrittenObjects.Capture(objects =>
        {
            using PdfStreamWriter streams = new(objects);
            SoftMaskWriter writer = new(objects, streams, s_lines, PdfStreamFilter.None);
            int open = objects.AllocateObjectNumber();
            objects.BeginObject(open).WriteNull();

            _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Write(page, mask, 1, default));
            objects.EndObject();
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void Arguments_AreChecked()
    {
        _ = WrittenObjects.Capture(objects =>
        {
            using PdfStreamWriter streams = new(objects);
            SoftMaskWriter writer = new(objects, streams, s_lines, PdfStreamFilter.None);
            DisplayList page = MaskedLayer(static id => SoftMask.CreateAlpha(id));

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(null!, SoftMask.CreateAlpha(new SubListId(0)), 1, default));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(page, null!, 1, default));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SoftMaskWriter(null!, streams, s_lines, PdfStreamFilter.None));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SoftMaskWriter(objects, null!, s_lines, PdfStreamFilter.None));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SoftMaskWriter(objects, streams, null!, PdfStreamFilter.None));
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-094")]
    public void CanceledToken_StopsTheMaskContent()
    {
        using CancellationTokenSource source = new();
        source.Cancel();
        DisplayList page = MaskedLayer(static id => SoftMask.CreateAlpha(id));
        var mask = SoftMask.CreateAlpha(new SubListId(0));
        _ = WrittenObjects.Capture(objects =>
        {
            using PdfStreamWriter streams = new(objects);
            SoftMaskWriter writer = new(objects, streams, s_lines, PdfStreamFilter.None);

            _ = Assert.ThrowsExactly<OperationCanceledException>(() => writer.Write(page, mask, 1, source.Token));
        });
    }

    // Determinism ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void Output_IsDeterministic()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        Array.Fill(table, (byte)9);
        DisplayList page = MaskedLayer(id => SoftMask.CreateLuminosity(id, new ColorF(0.2f, 0.4f, 0.6f, 0.8f), table), 0.5f);

        Emitted first = Emit(page);
        Emitted second = Emit(page);

        Assert.AreEqual(first.Content, second.Content);
        CollectionAssert.AreEqual(first.Objects.Order.ToArray(), second.Objects.Order.ToArray());
        foreach (int number in first.Objects.Order)
        {
            Assert.AreEqual(first.Objects[number], second.Objects[number]);
        }
    }

    // The whole writer ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-094")]
    [Requirement("FR-PDF-098")]
    public void DocumentWriter_WritesTheMask_AndTheLayerExtGStateNamesIt()
    {
        byte[] file = PageGroupFiles.Export([MaskedLayer(static id => SoftMask.CreateLuminosity(id, new ColorF(1, 0, 0, 1)))]);
        string text = Encoding.Latin1.GetString(file);

        // The page is object 3 and its content stream 4; the mask is the first object the page content refers to, then its group.
        Assert.Contains("<</Type/Mask/S/Luminosity/G 6 0 R/BC[0.2109 0.2109 0.2109]>>", text);
        Assert.Contains("<</Type/ExtGState/CA 1/ca 1/SMask 5 0 R>>", text);
        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0), "A page with a soft mask has a page group.");
    }
}
