// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the soft masks (T29.05.02, FR-SVG-042, FR-SVG-043, RR-SVG-004, spec 29 section 6.3): the <c>&lt;mask&gt;</c> of an alpha or a luminosity mask in the user space of the layer, the filter
/// matrices, the backdrop and the transfer table, masks that are the same value everywhere, and masks that are defined once. The expected markup is written out from the spec; the values that a browser
/// computes from the matrices are worked out here from the definition of the mask (0.30 R + 0.59 G + 0.11 B, times the alpha), not read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgMaskWriterTests
{
    private const string Red = "<rect x=\"10\" y=\"10\" width=\"30\" height=\"20\" fill=\"#ff0000\" />";
    private const string Blue = "<rect x=\"10\" y=\"10\" width=\"30\" height=\"20\" fill=\"#0000ff\" />";

    private const string Region = "maskUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"200\" height=\"100\"";

    private const string FilterRegion = "filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"200\" height=\"100\" color-interpolation-filters=\"sRGB\"";

    // Spec 29 section 6.3, written out.
    private const string AlphaMatrix = "0 0 0 0 1 0 0 0 0 1 0 0 0 0 1 0 0 0 1 0";
    private const string LuminosityMatrix = "0.30 0.59 0.11 0 0 0.30 0.59 0.11 0 0 0.30 0.59 0.11 0 0 0 0 0 1 0";

    private static readonly SizeF s_page = new(200f, 100f);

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

    private static void Fill(DisplayListBuilder builder, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rect(10f, 10f, 30f, 20f)), builder.AddPaint(new SolidPaint(color)));
    }

    private static void FillRed(DisplayListBuilder builder)
    {
        Fill(builder, new ColorF(1f, 0f, 0f, 1f));
    }

    private static void FillBlue(DisplayListBuilder builder)
    {
        Fill(builder, new ColorF(0f, 0f, 1f, 1f));
    }

    // A layer of the red rectangle whose mask is made from a sub-list of the content (blue rectangle by default).
    private static DisplayListBuilder Scene(Func<SubListId, SoftMask> makeMask, Action<DisplayListBuilder>? maskContent = null, float opacity = 1f)
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder sub = builder.BeginSubList();
        (maskContent ?? FillBlue).Invoke(sub);
        SubListId id = sub.EndSubList();
        builder.PushLayer(new LayerParams(opacity, mask: makeMask(id)));
        FillRed(builder);
        builder.PopLayer();
        return builder;
    }

    private static string Emit(DisplayListBuilder builder, SvgProfile profile = SvgProfile.Svg2, bool share = false)
    {
        DisplayList page = builder.Build();
        var definitions = new SvgDefinitions();
        SvgSharedContent? shared = null;
        if (share)
        {
            shared = new SvgSharedContent(definitions);
            shared.CountPage(page);
        }

        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, definitions, accessibility: false, profile: profile, sharedContent: shared).EmitPage(page);
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg").Attribute("xmlns:xlink", "http://www.w3.org/1999/xlink");
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">";
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        Assert.EndsWith("</svg>", svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    private static byte[] InvertingTable()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = (byte)(255 - i);
        }

        return table;
    }

    private static double[] ParseNumbers(string text)
    {
        return text.Split(' ').Select(static part => double.Parse(part, CultureInfo.InvariantCulture)).ToArray();
    }

    // What a browser makes of the pixel (r, g, b, a) after feColorMatrix type="matrix" with the 20 values, all in [0, 1], not premultiplied.
    private static double[] ApplyMatrix(double[] values, double r, double g, double b, double a)
    {
        double[] input = [r, g, b, a];
        double[] output = new double[4];
        for (int row = 0; row < 4; row++)
        {
            double sum = values[(row * 5) + 4];
            for (int column = 0; column < 4; column++)
            {
                sum += values[(row * 5) + column] * input[column];
            }

            output[row] = Math.Clamp(sum, 0d, 1d);
        }

        return output;
    }

    // ------------------------------------------------------------------ alpha masks (FR-SVG-042)

    [TestMethod]
    [Requirement("FR-SVG-042")]
    [Requirement("SR-SVG-003")]
    public void UnderSvg2_AnAlphaMask_IsAMaskOfTypeAlpha_WithTheContentAsItIs()
    {
        string svg = Emit(Scene(static id => SoftMask.CreateAlpha(id)));

        Assert.AreEqual(
            "<defs><mask id=\"mk1\" " + Region + " mask-type=\"alpha\" color-interpolation=\"sRGB\">" + Blue + "</mask></defs>"
            + "<g mask=\"url(#mk1)\">" + Red + "</g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void UnderSvg11_AnAlphaMask_IsTheContentFilteredToWhiteWithItsAlpha()
    {
        string svg = Emit(Scene(static id => SoftMask.CreateAlpha(id)), SvgProfile.Svg11);

        Assert.AreEqual(
            "<defs><filter id=\"fl1\" " + FilterRegion + "><feColorMatrix type=\"matrix\" values=\"" + AlphaMatrix + "\" /></filter>"
            + "<mask id=\"mk1\" " + Region + " color-interpolation=\"sRGB\"><g filter=\"url(#fl1)\">" + Blue + "</g></mask></defs>"
            + "<g mask=\"url(#mk1)\">" + Red + "</g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    [Requirement("RR-SVG-004")]
    public void TheAlphaMatrix_MakesTheLuminanceOfTheMaskItsAlpha()
    {
        double[] values = ParseNumbers(AlphaMatrix);

        // (r, g, b, alpha) of the content; the mask value of a pixel is the luminance of its color times its alpha, with any coefficients that sum to 1 (BT.709 here).
        (double R, double G, double B, double A)[] pixels = [(1, 0, 0, 1), (0, 0, 1, 0.5), (0.2, 0.9, 0.4, 0.25), (0, 0, 0, 1), (0.5, 0.5, 0.5, 0)];
        foreach ((double r, double g, double b, double a) in pixels)
        {
            double[] result = ApplyMatrix(values, r, g, b, a);
            double luminance = (0.2126 * result[0]) + (0.7152 * result[1]) + (0.0722 * result[2]);

            Assert.AreEqual(a, luminance * result[3], 2d / 255d, $"pixel ({r}, {g}, {b}, {a})");
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void AnAlphaMaskUnderSvg2_NeedsNoFilter_WithoutATable()
    {
        Assert.DoesNotContain("<filter", Emit(Scene(static id => SoftMask.CreateAlpha(id))));
    }

    // ------------------------------------------------------------------ luminosity masks (FR-SVG-043)

    [TestMethod]
    [Requirement("FR-SVG-043")]
    [Requirement("SR-SVG-003")]
    [DataRow(SvgProfile.Svg11)]
    [DataRow(SvgProfile.Svg2)]
    public void ALuminosityMask_IsTheContentFilteredToGray_InAnSrgbMask_UnderBothProfiles(SvgProfile profile)
    {
        string svg = Emit(Scene(static id => SoftMask.CreateLuminosity(id)), profile);

        // Black backdrop and no table: no rectangle under the content, because black under the content gives the same L × alpha.
        Assert.AreEqual(
            "<defs><filter id=\"fl1\" " + FilterRegion + "><feColorMatrix type=\"matrix\" values=\"" + LuminosityMatrix + "\" /></filter>"
            + "<mask id=\"mk1\" " + Region + " color-interpolation=\"sRGB\"><g filter=\"url(#fl1)\">" + Blue + "</g></mask></defs>"
            + "<g mask=\"url(#mk1)\">" + Red + "</g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    [Requirement("RR-SVG-004")]
    public void TheLuminosityMatrix_GivesTheGrayOfTheDisplayListLuminosity_KeepingTheAlpha()
    {
        double[] values = ParseNumbers(LuminosityMatrix);

        // The three rows are the same and sum to 1, so every color becomes the gray of its 0.30 R + 0.59 G + 0.11 B and a white stays white.
        for (int row = 0; row < 3; row++)
        {
            Assert.AreEqual(1d, values[row * 5] + values[(row * 5) + 1] + values[(row * 5) + 2], 1e-12);
            Assert.AreEqual(0d, values[(row * 5) + 3] + values[(row * 5) + 4]);
        }

        (double R, double G, double B, double A, double Expected)[] pixels =
        [
            (1, 0, 0, 1, 0.30),
            (0, 1, 0, 1, 0.59),
            (0, 0, 1, 1, 0.11),
            (1, 1, 1, 1, 1.00),
            (0, 0, 0, 1, 0.00),
            (1, 0.5, 0, 0.5, 0.5 * (0.30 + 0.295)),
            (0.2, 0.4, 0.6, 0.8, 0.8 * ((0.30 * 0.2) + (0.59 * 0.4) + (0.11 * 0.6))),
        ];
        foreach ((double r, double g, double b, double a, double expected) in pixels)
        {
            double[] result = ApplyMatrix(values, r, g, b, a);

            // A gray: its luminance is the gray under any coefficients that sum to 1 (BT.709 here), and the mask value is that times the alpha.
            double luminance = (0.2126 * result[0]) + (0.7152 * result[1]) + (0.0722 * result[2]);
            Assert.AreEqual(result[0], result[1], 1e-12);
            Assert.AreEqual(result[1], result[2], 1e-12);
            Assert.AreEqual(a, result[3], 1e-12);
            Assert.AreEqual(expected, luminance * result[3], 2d / 255d, $"pixel ({r}, {g}, {b}, {a})");
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void TheCoefficients_AreTheOnesOfTheSpec()
    {
        Assert.AreEqual(0.30, SvgMaskWriter.RedWeight);
        Assert.AreEqual(0.59, SvgMaskWriter.GreenWeight);
        Assert.AreEqual(0.11, SvgMaskWriter.BlueWeight);
        Assert.AreEqual(255d * 0.30, SvgMaskWriter.Luminosity(new Rgba32(255, 0, 0, 255)), 1e-9);
        Assert.AreEqual(255d, SvgMaskWriter.Luminosity(new Rgba32(255, 255, 255, 0)), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ABackdropColor_IsARectangleOfTheRegionUnderTheContent()
    {
        string svg = Emit(Scene(static id => SoftMask.CreateLuminosity(id, new ColorF(0.2f, 0.4f, 0.6f, 1f))));

        Assert.AreEqual(
            "<defs><filter id=\"fl1\" " + FilterRegion + "><feColorMatrix type=\"matrix\" values=\"" + LuminosityMatrix + "\" /></filter>"
            + "<mask id=\"mk1\" " + Region + " color-interpolation=\"sRGB\"><g filter=\"url(#fl1)\">"
            + "<rect x=\"0\" y=\"0\" width=\"200\" height=\"100\" fill=\"#336699\" />" + Blue + "</g></mask></defs>"
            + "<g mask=\"url(#mk1)\">" + Red + "</g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void TheAlphaOfTheBackdrop_IsMultipliedIntoItsColor()
    {
        // White at an alpha of 0.2 over black is the gray 0.2 × 255 = 51 = 0x33, which is what the raster backend and the PDF writer composite.
        Assert.AreEqual(new Rgba32(0x33, 0x33, 0x33, 255), SvgMaskWriter.OpaqueBackdrop(SoftMask.CreateLuminosity(new SubListId(0), new ColorF(1f, 1f, 1f, 0.2f))));
        Assert.AreEqual(new Rgba32(0, 0, 0, 255), SvgMaskWriter.OpaqueBackdrop(SoftMask.CreateLuminosity(new SubListId(0))));
        Assert.AreEqual(new Rgba32(0, 0, 0, 255), SvgMaskWriter.OpaqueBackdrop(SoftMask.CreateAlpha(new SubListId(0))));
        Assert.AreEqual(new Rgba32(0x33, 0x66, 0x99, 255), SvgMaskWriter.OpaqueBackdrop(SoftMask.CreateLuminosity(new SubListId(0), new ColorF(0.2f, 0.4f, 0.6f, 1f))));
    }

    // ------------------------------------------------------------------ transfer tables

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ATransferTable_OfAnAlphaMask_IsATableFunctionOnTheAlpha()
    {
        string svg = Emit(Scene(static id => SoftMask.CreateAlpha(id, InvertingTable())));

        // 255 - i over 255: 1, 254/255 = 0.9961, 253/255 = 0.9922 … 1/255 = 0.0039, 0.
        Match filter = Regex.Match(svg, "<filter id=\"fl1\" " + Regex.Escape(FilterRegion) + "><feComponentTransfer><feFuncA type=\"table\" tableValues=\"([^\"]*)\" /></feComponentTransfer></filter>");
        Assert.IsTrue(filter.Success, svg);
        string values = filter.Groups[1].Value;
        Assert.StartsWith("1 0.9961 0.9922 0.9882 ", values);
        Assert.EndsWith(" 0.0078 0.0039 0", values);
        Assert.Contains("<mask id=\"mk1\" " + Region + " mask-type=\"alpha\" color-interpolation=\"sRGB\"><g filter=\"url(#fl1)\">" + Blue + "</g></mask>", svg);
        Assert.Contains("<g mask=\"url(#mk1)\">", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ATransferTable_MapsEveryEightBitValueToItsEntry()
    {
        string svg = Emit(Scene(static id => SoftMask.CreateAlpha(id, InvertingTable())));
        double[] values = ParseNumbers(Regex.Match(svg, "tableValues=\"([^\"]*)\"").Groups[1].Value);

        // type="table" with n values interpolates between k/(n - 1) and (k + 1)/(n - 1): at i/255 the value is entry i.
        Assert.HasCount(SoftMask.TransferTableLength, values);
        for (int i = 0; i < values.Length; i++)
        {
            Assert.AreEqual((255 - i) / 255d, values[i], 1e-4, "entry " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ATransferTable_OfALuminosityMask_FollowsTheMatrixOnTheThreeColorChannels_AndNeedsTheBackdrop()
    {
        string svg = Emit(Scene(static id => SoftMask.CreateLuminosity(id, new ColorF(0f, 0f, 0f, 1f), InvertingTable())));
        string values = Regex.Match(svg, "tableValues=\"([^\"]*)\"").Groups[1].Value;

        Assert.Contains(
            "<filter id=\"fl1\" " + FilterRegion + "><feColorMatrix type=\"matrix\" values=\"" + LuminosityMatrix + "\" />"
            + "<feComponentTransfer><feFuncR type=\"table\" tableValues=\"" + values + "\" /><feFuncG type=\"table\" tableValues=\"" + values + "\" /><feFuncB type=\"table\" tableValues=\"" + values + "\" /></feComponentTransfer></filter>",
            svg);

        // The table maps the value of an opaque pixel, so even a black backdrop is drawn: it makes every pixel of the region opaque.
        Assert.Contains("<g filter=\"url(#fl1)\"><rect x=\"0\" y=\"0\" width=\"200\" height=\"100\" fill=\"#000000\" />" + Blue + "</g>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ATableThatMapsEveryValueToItself_IsLeftOut()
    {
        byte[] identity = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < identity.Length; i++)
        {
            identity[i] = (byte)i;
        }

        string withTable = Emit(Scene(id => SoftMask.CreateLuminosity(id, new ColorF(0f, 0f, 0f, 1f), identity)));
        string without = Emit(Scene(static id => SoftMask.CreateLuminosity(id)));

        Assert.AreEqual(without, withTable);
        Assert.DoesNotContain("feComponentTransfer", withTable);
    }

    // ------------------------------------------------------------------ the space and the region of the mask

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void TheRegion_IsThePageSeenFromTheSpaceOfTheLayer()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder sub = builder.BeginSubList();
        FillBlue(sub);
        SubListId id = sub.EndSubList();
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();
        builder.PopTransform();

        string svg = Emit(builder);

        // The page is 200 × 100 and the space is twice as large, so the page is 100 × 50 in it.
        Assert.AreEqual(
            "<defs><mask id=\"mk1\" maskUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"100\" height=\"50\" mask-type=\"alpha\" color-interpolation=\"sRGB\">" + Blue + "</mask></defs>"
            + "<g transform=\"matrix(2 0 0 2 0 0)\"><g mask=\"url(#mk1)\">" + Red + "</g></g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void TheRegion_FollowsATranslationAndARotation()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder sub = builder.BeginSubList();
        FillBlue(sub);
        SubListId id = sub.EndSubList();
        builder.PushTransform(Matrix3x2.CreateTranslation(50f, 20f));
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();
        builder.PopTransform();
        builder.PushTransform(new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();
        builder.PopTransform();

        string svg = Emit(builder);

        // A point (x, y) of the page is (x - 50, y - 20) in the translated space: the page is x from -50 to 150 and y from -20 to 80 there.
        Assert.Contains("<mask id=\"mk1\" maskUnits=\"userSpaceOnUse\" x=\"-50\" y=\"-20\" width=\"200\" height=\"100\"", svg);

        // The matrix (0 1 -1 0 0 0) takes (x, y) to (-y, x), so a page point (u, v) is (v, -u) in the space: x from 0 to 100 and y from -200 to 0.
        Assert.Contains("<mask id=\"mk2\" maskUnits=\"userSpaceOnUse\" x=\"0\" y=\"-200\" width=\"100\" height=\"200\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void ASpaceThatCollapses_HasNoAreaToSee_SoTheLayerIsNotWritten()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder sub = builder.BeginSubList();
        FillBlue(sub);
        SubListId id = sub.EndSubList();
        builder.PushTransform(Matrix3x2.CreateScale(0f, 1f));
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();
        builder.PopTransform();

        Assert.AreEqual(string.Empty, Emit(builder));
    }

    [TestMethod]
    public void TheRegion_IsRoundedOutwardToTheCoordinatePrecision()
    {
        // 1/3 of the page: 66.667 wide would be written as 66.667 and 33.333 with 3 decimals, outward from 66.6666… and 33.3333….
        Assert.IsTrue(SvgRegion.TryMap(new SvgRegion(0d, 0d, 200d, 100d), Matrix3x2.CreateScale(1f / 3f), 3, out SvgRegion region));

        Assert.AreEqual(0d, region.MinX);
        Assert.AreEqual(66.667d, region.MaxX, 1e-9);
        Assert.AreEqual(33.334d, region.MaxY, 1e-9);
        Assert.IsTrue(region.MaxX >= 200d / 3d);
        Assert.IsTrue(region.MaxY >= 100d / 3d);
    }

    [TestMethod]
    public void TheRegion_HasNoResult_WhenItHasNoArea()
    {
        Assert.IsFalse(SvgRegion.TryMap(new SvgRegion(0d, 0d, 200d, 100d), Matrix3x2.CreateScale(0f, 1f), 3, out _));
        Assert.IsFalse(SvgRegion.TryMap(new SvgRegion(0d, 0d, 200d, 100d), new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f), 3, out _));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    [Requirement("SR-SVG-002")]
    public void TheMask_IsDefinedBeforeTheClipOfTheLayer_AndTheClipWrapsTheGroup()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder sub = builder.BeginSubList();
        FillBlue(sub);
        SubListId id = sub.EndSubList();
        PathId clip = builder.AddPath(Rect(0f, 0f, 100f, 50f));
        builder.PushLayer(new LayerParams(0.5f, clipPathId: clip, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();

        string svg = Emit(builder);

        Assert.AreEqual(
            "<defs><mask id=\"mk1\" " + Region + " mask-type=\"alpha\" color-interpolation=\"sRGB\">" + Blue + "</mask>"
            + "<clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"100\" height=\"50\" clip-rule=\"nonzero\" /></clipPath></defs>"
            + "<g clip-path=\"url(#cp1)\"><g opacity=\"0.5\" mask=\"url(#mk1)\">" + Red + "</g></g>",
            svg);
    }

    // ------------------------------------------------------------------ content that draws nothing

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void AnAlphaMaskOfNothing_HidesTheLayer_AndWritesNothing()
    {
        foreach (SvgProfile profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 })
        {
            Assert.AreEqual(string.Empty, Emit(Scene(static id => SoftMask.CreateAlpha(id), static _ => { }), profile), profile.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ALuminosityMaskOfNothingOverBlack_HidesTheLayer()
    {
        Assert.AreEqual(string.Empty, Emit(Scene(static id => SoftMask.CreateLuminosity(id), static _ => { }), SvgProfile.Svg11));
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ALuminosityMaskOfNothingOverWhite_IsNoMask()
    {
        Assert.AreEqual(Red, Emit(Scene(static id => SoftMask.CreateLuminosity(id, new ColorF(1f, 1f, 1f, 1f)), static _ => { })));
        Assert.AreEqual("<g opacity=\"0.5\">" + Red + "</g>", Emit(Scene(static id => SoftMask.CreateLuminosity(id, new ColorF(1f, 1f, 1f, 1f)), static _ => { }, opacity: 0.5f)));
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ALuminosityMaskOfNothingOverGray_IsOneGrayRectangle_WhateverTheProfile()
    {
        // #333333 has the luminosity 51 under any coefficients that sum to 1, and under 0.30 R + 0.59 G + 0.11 B.
        string svg = Emit(Scene(static id => SoftMask.CreateLuminosity(id, new ColorF(0.2f, 0.2f, 0.2f, 1f)), static _ => { }), SvgProfile.Svg2);

        Assert.AreEqual(
            "<defs><mask id=\"mk1\" " + Region + " color-interpolation=\"sRGB\"><rect x=\"0\" y=\"0\" width=\"200\" height=\"100\" fill=\"#333333\" /></mask></defs>"
            + "<g mask=\"url(#mk1)\">" + Red + "</g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void AnAlphaMaskOfNothing_IsTheFirstEntryOfItsTable()
    {
        byte[] table = InvertingTable();
        table[0] = 100;

        // The alpha of nothing is 0, which the table maps to 100: a mask of the gray 0x64 everywhere, as a luminance mask, because an alpha mask would read the rectangle as 1.
        string svg = Emit(Scene(id => SoftMask.CreateAlpha(id, table), static _ => { }));

        Assert.Contains("<mask id=\"mk1\" " + Region + " color-interpolation=\"sRGB\"><rect x=\"0\" y=\"0\" width=\"200\" height=\"100\" fill=\"#646464\" /></mask>", svg);
        Assert.DoesNotContain("<filter", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-043")]
    public void ANothingMask_ThatItsTableMapsToZero_HidesTheLayer()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        table[0] = 0;
        table[255] = 7;

        Assert.AreEqual(string.Empty, Emit(Scene(id => SoftMask.CreateLuminosity(id, new ColorF(0f, 0f, 0f, 1f), table), static _ => { })));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ALayerThatPaintsNothing_NeedsNoMask()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder sub = builder.BeginSubList();
        FillBlue(sub);
        SubListId id = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(id)));
        builder.PopLayer();

        Assert.AreEqual(string.Empty, Emit(builder));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void ALayerWithOpacityZero_NeedsNoMask()
    {
        Assert.AreEqual(string.Empty, Emit(Scene(static id => SoftMask.CreateAlpha(id), opacity: 0f)));
    }

    // ------------------------------------------------------------------ equal masks are written once (FR-SVG-032)

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void EqualMasks_InTheSameSpace_AreOneDefinition()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder first = builder.BeginSubList();
        FillBlue(first);
        SubListId one = first.EndSubList();
        DisplayListBuilder second = builder.BeginSubList();
        FillBlue(second);
        SubListId two = second.EndSubList();

        // The same sub-list twice, and another sub-list with the same content.
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(one)));
        FillRed(builder);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(one)));
        FillRed(builder);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(two)));
        FillRed(builder);
        builder.PopLayer();

        string svg = Emit(builder);

        Assert.AreEqual(1, Regex.Count(svg, "<mask "));
        Assert.AreEqual(3, Regex.Count(svg, Regex.Escape("<g mask=\"url(#mk1)\">")));
        Assert.DoesNotContain("mk2", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void ADifferentMask_OrAnotherPartOfTheSpace_IsAnotherDefinition()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder sub = builder.BeginSubList();
        FillBlue(sub);
        SubListId id = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(id)));
        FillRed(builder);
        builder.PopLayer();
        builder.PushTransform(Matrix3x2.CreateTranslation(10f, 0f));
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(id)));
        FillRed(builder);
        builder.PopLayer();
        builder.PopTransform();

        string svg = Emit(builder);

        Assert.AreEqual(3, Regex.Count(svg, "<mask "));
        Assert.Contains("<g mask=\"url(#mk1)\">", svg);
        Assert.Contains("<g mask=\"url(#mk2)\">", svg);
        Assert.Contains("<g mask=\"url(#mk3)\">", svg);
        Assert.Contains("x=\"-10\" y=\"0\" width=\"200\" height=\"100\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void MasksThatNeedTheSameFilter_ShareIt()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder first = builder.BeginSubList();
        FillBlue(first);
        SubListId one = first.EndSubList();
        DisplayListBuilder second = builder.BeginSubList();
        Fill(second, new ColorF(0f, 1f, 0f, 1f));
        SubListId two = second.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(one)));
        FillRed(builder);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(two)));
        FillRed(builder);
        builder.PopLayer();

        string svg = Emit(builder);

        Assert.AreEqual(1, Regex.Count(svg, "<filter "));
        Assert.AreEqual(2, Regex.Count(svg, "<mask "));
        Assert.AreEqual(2, Regex.Count(svg, Regex.Escape("<g filter=\"url(#fl1)\">")));
    }

    // ------------------------------------------------------------------ masks in masks, in sub-lists and in tiles

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void AMaskWhoseContentHasAMaskedLayer_DefinesTheInnerMaskFirst()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder inner = builder.BeginSubList();
        FillBlue(inner);
        SubListId innerId = inner.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(innerId)));
        FillRed(outer);
        outer.PopLayer();
        SubListId outerId = outer.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(outerId)));
        FillRed(builder);
        builder.PopLayer();

        string svg = Emit(builder);

        Assert.AreEqual(
            "<defs><mask id=\"mk1\" " + Region + " mask-type=\"alpha\" color-interpolation=\"sRGB\">" + Blue + "</mask>"
            + "<mask id=\"mk2\" " + Region + " mask-type=\"alpha\" color-interpolation=\"sRGB\"><g mask=\"url(#mk1)\">" + Red + "</g></mask></defs>"
            + "<g mask=\"url(#mk2)\">" + Red + "</g>",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    [Requirement("FR-SVG-033")]
    public void ASubListWithAMaskedLayer_IsWrittenWhereItIsDrawn_NotShared()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder maskContent = builder.BeginSubList();
        FillBlue(maskContent);
        SubListId maskId = maskContent.EndSubList();
        DisplayListBuilder logo = builder.BeginSubList();
        logo.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(maskId)));
        FillRed(logo);
        logo.PopLayer();
        SubListId logoId = logo.EndSubList();
        builder.DrawList(logoId);
        builder.DrawList(logoId, Matrix3x2.CreateTranslation(100f, 0f));

        string svg = Emit(builder, SvgProfile.Svg2, share: true);

        // Drawn twice, but never a <use>: the region of the mask is not the same in both places.
        Assert.DoesNotContain("<use", svg);
        Assert.AreEqual(2, Regex.Count(svg, "<mask "));
        Assert.Contains("<g mask=\"url(#mk1)\">", svg);
        Assert.Contains("<g transform=\"matrix(1 0 0 1 100 0)\"><g mask=\"url(#mk2)\">", svg);
        Assert.Contains("x=\"-100\" y=\"0\" width=\"200\" height=\"100\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-042")]
    public void AMaskInATile_HasTheTileAsItsRegion()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder maskContent = builder.BeginSubList();
        FillBlue(maskContent);
        SubListId maskId = maskContent.EndSubList();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(maskId)));
        FillRed(tile);
        tile.PopLayer();
        SubListId tileId = tile.EndSubList();
        builder.FillPath(
            builder.AddPath(Rect(0f, 0f, 100f, 100f)),
            builder.AddPaint(PatternPaint.FromSubList(tileId, new RectangleF(2f, 3f, 10f, 10f))));

        string svg = Emit(builder, SvgProfile.Svg2);

        Assert.Contains("<mask id=\"mk1\" maskUnits=\"userSpaceOnUse\" x=\"2\" y=\"3\" width=\"10\" height=\"10\" mask-type=\"alpha\" color-interpolation=\"sRGB\">", svg);
        Assert.Contains("<g mask=\"url(#mk1)\">" + Red + "</g>", svg);
    }

    // ------------------------------------------------------------------ the writer itself

    [TestMethod]
    public void TheWriter_RefusesWhatIsNotAMaskOrAProfile()
    {
        var definitions = new SvgDefinitions();
        var mask = SoftMask.CreateAlpha(new SubListId(0));
        var region = new SvgRegion(0d, 0d, 10d, 10d);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgMaskWriter.Define(null!, SvgProfile.Svg2, mask, region, new SvgPageBuffer()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgMaskWriter.Define(definitions, SvgProfile.Svg2, null!, region, new SvgPageBuffer()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgMaskWriter.Define(definitions, SvgProfile.Svg2, mask, region, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgMaskWriter.Define(definitions, (SvgProfile)9, mask, region, new SvgPageBuffer()));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => SvgMaskWriter.Define(definitions, SvgProfile.Svg2, mask, region, new SvgPageBuffer().StartElement("g")));
    }

    [TestMethod]
    [Requirement("SR-SVG-003")]
    public void WriteReference_WritesTheMaskAttribute()
    {
        var buffer = new SvgPageBuffer();
        _ = buffer.StartElement("g");
        SvgMaskWriter.WriteReference(buffer, "mk4");
        _ = buffer.EndElement();
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            buffer.ReplayTo(writer);
            writer.Finish();
        }

        Assert.AreEqual("<g mask=\"url(#mk4)\" />", text.ToString());
    }
}
