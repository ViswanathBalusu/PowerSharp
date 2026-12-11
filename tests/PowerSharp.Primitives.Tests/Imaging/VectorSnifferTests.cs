// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using static PowerSharp.Primitives.Tests.ImageFixtures;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// Header readers of the vector formats (T14.07.03, FR-IMG-171, FR-IMG-173, FR-IMG-174, spec 14 sections 6.1.7 to 6.1.9):
/// EMF, WMF, SVG and SVGZ, plus the PICT frame.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VectorSnifferTests
{
    private const float PointsPerMillimeter = 72f / 25.4f;

    // ---- EMF ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Emf_FrameAndDevice_GiveSizeResolutionAndPointSize()
    {
        // A 1920 x 1080 device of 508 x 286 mm (96 dpi); the frame is 100 x 50 mm in 0.01 mm.
        byte[] emf = EmfHeader([0, 0, 199, 99], [0, 0, 10_000, 5_000], 1920, 1080, 508, 286);

        ImageInfo info = SniffHarness.Read(emf);

        Assert.AreEqual(ImageFormat.Emf, info.Format);
        Assert.AreEqual(200, info.PixelWidth);
        Assert.AreEqual(100, info.PixelHeight);
        Assert.AreEqual(96.0, info.DpiX, 0.1);
        Assert.AreEqual(96.0, info.DpiY, 0.2);
        Assert.IsNotNull(info.VectorSizePoints);
        Assert.AreEqual(100 * PointsPerMillimeter, info.VectorSizePoints.Value.Width, 0.01);
        Assert.AreEqual(50 * PointsPerMillimeter, info.VectorSizePoints.Value.Height, 0.01);
        Assert.AreEqual(ImageColorType.Unknown, info.ColorType);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Emf_Micrometers_TakePrecedenceOverMillimeters()
    {
        // 1000 pixels over 254,000 micrometers is exactly 100 dpi; the millimeter field says something else.
        byte[] emf = EmfHeader([0, 0, 99, 99], [0, 0, 2_540, 2_540], 1000, 1000, 100, 100, 254_000, 254_000);

        ImageInfo info = SniffHarness.Read(emf);
        Assert.AreEqual(100.0, info.DpiX, 0.001);
        Assert.AreEqual(100.0, info.DpiY, 0.001);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Emf_EmptyFrame_FallsBackToTheBoundsAtTheDeviceResolution()
    {
        // 300 x 150 pixels at 100 dpi are 3 x 1.5 inches.
        byte[] emf = EmfHeader([10, 20, 309, 169], [0, 0, 0, 0], 1000, 1000, 254, 254);

        ImageInfo info = SniffHarness.Read(emf);
        Assert.AreEqual(300, info.PixelWidth);
        Assert.AreEqual(150, info.PixelHeight);
        Assert.IsNotNull(info.VectorSizePoints);
        Assert.AreEqual(216.0, info.VectorSizePoints.Value.Width, 0.01);
        Assert.AreEqual(108.0, info.VectorSizePoints.Value.Height, 0.01);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Emf_EmptyBoundsAndFrame_HaveNoSize()
    {
        ImageInfo info = SniffHarness.Read(EmfHeader([0, 0, -1, -1], [0, 0, 0, 0], 1920, 1080, 508, 286));

        Assert.AreEqual(0, info.PixelWidth);
        Assert.IsNull(info.VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Emf_UnknownDeviceSize_UsesNinetySixDpiForTheBoundsFallback()
    {
        ImageInfo info = SniffHarness.Read(EmfHeader([0, 0, 95, 95], [0, 0, 0, 0], 0, 0, 0, 0));

        Assert.AreEqual(0.0, info.DpiX);
        Assert.IsNotNull(info.VectorSizePoints);
        Assert.AreEqual(72.0, info.VectorSizePoints.Value.Width, 0.01);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Emf_MalformedHeader_ReturnsFalse()
    {
        byte[] emf = EmfHeader([0, 0, 9, 9], [0, 0, 100, 100], 1000, 1000, 100, 100);

        Assert.IsNull(SniffHarness.Identify(emf[..80]), "cut before the device fields");
        Assert.IsNull(SniffHarness.Identify(WithU32(emf, 4, 40)), "record size below the header size");
        Assert.AreEqual(ImageFormat.Emf, SniffHarness.Read(emf).Format);

        // Extreme coordinates do not overflow.
        ImageInfo extreme = SniffHarness.Read(EmfHeader([int.MinValue, int.MinValue, int.MaxValue, int.MaxValue], [int.MinValue, 0, int.MaxValue, 100], 1, 1, 1, 1));
        Assert.AreEqual(int.MaxValue, extreme.PixelWidth);
    }

    // ---- WMF ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Wmf_Placeable_GivesTheBoxInPointsAndTheUnits()
    {
        ImageInfo info = SniffHarness.Read(WmfPlaceableImage(0, 0, 2880, 1440, 1440));

        Assert.AreEqual(ImageFormat.Wmf, info.Format);
        Assert.AreEqual(1440.0, info.DpiX);
        Assert.AreEqual(1440.0, info.DpiY);
        Assert.AreEqual(0, info.PixelWidth);
        Assert.AreEqual(new SizeF(144, 72), info.VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Wmf_Placeable_UsesTheAbsoluteExtentOfAFlippedBox()
    {
        ImageInfo info = SniffHarness.Read(WmfPlaceableImage(100, 400, -100, 100, 100));

        Assert.AreEqual(new SizeF(144, 216), info.VectorSizePoints);
        Assert.AreEqual(100.0, info.DpiX);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Wmf_PlaceableWithoutUnits_HasNoSize()
    {
        ImageInfo info = SniffHarness.Read(WmfPlaceableImage(0, 0, 100, 100, 0));

        Assert.IsNull(info.VectorSizePoints);
        Assert.AreEqual(0.0, info.DpiX);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Wmf_Standard_UsesTheFirstWindowExtentInTheUnitOfTheMapMode()
    {
        // The window extent record stores y before x. Units per inch by mode: 96 (text), 254, 2540, 100, 1000, 1440, and 1440 for the free modes.
        (ushort Mode, int PerInch)[] modes = [(1, 96), (2, 254), (3, 2540), (4, 100), (5, 1000), (6, 1440), (7, 1440), (8, 1440)];

        foreach ((ushort mode, int perInch) in modes)
        {
            byte[] wmf = WmfRecords((0x0103, [mode]), (0x020C, [500, 1000]), (0x020C, [9, 9]));

            ImageInfo info = SniffHarness.Read(wmf);
            Assert.AreEqual((double)perInch, info.DpiX, "mode " + mode);
            Assert.IsNotNull(info.VectorSizePoints, "mode " + mode);
            Assert.AreEqual(1000f * 72f / perInch, info.VectorSizePoints.Value.Width, 0.01f, "mode " + mode);
            Assert.AreEqual(500f * 72f / perInch, info.VectorSizePoints.Value.Height, 0.01f, "mode " + mode);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Wmf_Standard_WithoutAMapModeAssumesMmText()
    {
        ImageInfo info = SniffHarness.Read(WmfRecords((0x020C, [96, 192])));

        Assert.AreEqual(new SizeF(144, 72), info.VectorSizePoints);
        Assert.AreEqual(96.0, info.DpiX);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Wmf_Standard_WithoutAnExtent_IsIdentifiedWithoutASize()
    {
        ImageInfo info = SniffHarness.Read(WmfRecords((0x0103, [8])));

        Assert.AreEqual(ImageFormat.Wmf, info.Format);
        Assert.IsNull(info.VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Wmf_MalformedRecords_StopTheScan()
    {
        // A record size below 3 words, a record running past the data, and an extent after the end-of-file record.
        byte[] tiny = Concat(WmfRecords()[..18], U32(false, 1), U16(false, 0x020C), U16(false, 5), U16(false, 5));
        Assert.IsNull(SniffHarness.Read(tiny).VectorSizePoints);

        byte[] runaway = Concat(WmfRecords()[..18], U32(false, 0x7FFFFFFF), U16(false, 0x0103));
        Assert.IsNull(SniffHarness.Read(runaway).VectorSizePoints);

        byte[] afterEof = Concat(WmfRecords()[..18], U32(false, 3), U16(false, 0), U32(false, 5), U16(false, 0x020C), U16(false, 5), U16(false, 5));
        Assert.IsNull(SniffHarness.Read(afterEof).VectorSizePoints);

        Assert.IsNull(SniffHarness.Identify(WmfPlaceableImage(0, 0, 10, 10, 96)[..20]), "placeable header cut");
    }

    // ---- SVG ----

    private static byte[] Svg(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    private static SizeF SvgSize(string text)
    {
        ImageInfo info = SniffHarness.Read(Svg(text));
        Assert.AreEqual(ImageFormat.Svg, info.Format);
        Assert.IsNotNull(info.VectorSizePoints);
        return info.VectorSizePoints.Value;
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_AbsoluteWidthAndHeight_GiveThePointSize()
    {
        Assert.AreEqual(new SizeF(75, 37.5f), SvgSize("<svg width=\"100\" height=\"50\"/>"));
        Assert.AreEqual(new SizeF(75, 37.5f), SvgSize("<svg width=\"100px\" height=\"50px\"/>"));
        Assert.AreEqual(new SizeF(100, 50), SvgSize("<svg width=\"100pt\" height=\"50pt\"/>"));
        Assert.AreEqual(new SizeF(72, 36), SvgSize("<svg width=\"1in\" height=\"0.5in\"/>"));
        Assert.AreEqual(new SizeF(12, 24), SvgSize("<svg width=\"1pc\" height=\"2pc\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_MetricUnits_AreConverted()
    {
        SizeF size = SvgSize("<svg width=\"25.4mm\" height=\"2.54cm\"/>");

        Assert.AreEqual(72f, size.Width, 0.001f);
        Assert.AreEqual(72f, size.Height, 0.001f);
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_NumberForms_AreParsedWithoutTheCurrentCulture()
    {
        Assert.AreEqual(new SizeF(0.375f, 3), SvgSize("<svg width=\".5\" height=\"+4\"/>"));
        Assert.AreEqual(new SizeF(75, 150), SvgSize("<svg width=\"1e2\" height=\"2E+2\"/>"));
        Assert.AreEqual(new SizeF(0.75f, 7.5f), SvgSize("<svg width=\"100e-2\" height=\"10.\"/>"));
        Assert.AreEqual(new SizeF(75, 112.5f), SvgSize("<svg width='  100  ' height=\"100 px\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_ViewBoxWithoutAbsoluteSize_GivesTheBoxInPixels()
    {
        Assert.AreEqual(new SizeF(150, 75), SvgSize("<svg viewBox=\"0 0 200 100\"/>"));
        Assert.AreEqual(new SizeF(150, 75), SvgSize("<svg viewBox=\"10,20,200,100\"/>"));
        Assert.AreEqual(new SizeF(150, 75), SvgSize("<svg viewBox=\" 10 , 20 , 200 , 100 \"/>"));
        Assert.AreEqual(new SizeF(0.75f, 0.75f), SvgSize("<svg viewBox=\"0 0 1e0 1\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_RelativeLengthsWithAViewBox_FallBackToTheBox()
    {
        Assert.AreEqual(new SizeF(150, 75), SvgSize("<svg width=\"100%\" height=\"100%\" viewBox=\"0 0 200 100\"/>"));
        Assert.AreEqual(new SizeF(150, 75), SvgSize("<svg width=\"10em\" height=\"5ex\" viewBox=\"0 0 200 100\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_OneAbsoluteSideWithAViewBox_KeepsTheAspectRatioOfTheBox()
    {
        Assert.AreEqual(new SizeF(150, 75), SvgSize("<svg width=\"200\" viewBox=\"0 0 200 100\"/>"));
        Assert.AreEqual(new SizeF(150, 75), SvgSize("<svg height=\"100\" viewBox=\"0 0 200 100\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_WithoutAnySize_Is300By150Pixels()
    {
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg width=\"50%\" height=\"1em\"/>"));

        // One absolute side without a view box: the other side is the default.
        Assert.AreEqual(new SizeF(75, 112.5f), SvgSize("<svg width=\"100\"/>"));
        Assert.AreEqual(new SizeF(225, 37.5f), SvgSize("<svg height=\"50\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_InvalidSizes_AreIgnored()
    {
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg width=\"0\" height=\"-5\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg width=\"abc\" height=\"10 meters\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg width=\"1e9999\" height=\"1e-9999\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg width=\"\" height=\"px\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg viewBox=\"0 0 0 100\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg viewBox=\"0 0 200\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg viewBox=\"0 0 200 -100\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg viewBox=\"0 0 200 100 5\"/>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg viewBox=\"0,,0 200 100\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_OnlyTheRootElementDecidesTheSize()
    {
        Assert.AreEqual(new SizeF(75, 75), SvgSize("<svg width=\"100\" height=\"100\"><svg width=\"5\" height=\"5\"/><rect width=\"9\" height=\"9\"/></svg>"));
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg><rect width=\"9\" height=\"9\"/></svg>"));

        // Attributes that merely end in the name, or are namespaced, are other attributes.
        Assert.AreEqual(new SizeF(225, 112.5f), SvgSize("<svg data-width=\"9\" my:height=\"9\" Width=\"9\"/>"));
        Assert.AreEqual(new SizeF(75, 150), SvgSize("<svg x=\"1\" width=\"100\" xlink:href=\"a\" height=\"200\"/>"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_AttributeSyntax_IsAcceptedInItsXmlForms()
    {
        Assert.AreEqual(new SizeF(75, 150), SvgSize("<svg\n  width = '100'\n\theight\r\n=\r\n\"200\"\n/>"));
        Assert.AreEqual(new SizeF(75, 150), SvgSize("<svg:svg xmlns:svg=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"200\"/>"));
        Assert.AreEqual(new SizeF(75, 150), SvgSize("<svg attr=\"a>b/c\" width=\"100\" height=\"200\">"));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_BeforeTheRoot_ByteOrderMarkDeclarationCommentsInstructionsAndDoctypeAreSkipped()
    {
        string prolog = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- <svg width=\"1\" height=\"1\"> -->\n<?xml-stylesheet href=\"a.css\"?>\n"
            + "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"x.dtd\" [ <!ENTITY e \"<svg width='2'>\"> ]>\n";
        byte[] body = Svg(prolog + "<svg width=\"100\" height=\"200\"/>");

        Assert.AreEqual(new SizeF(75, 150), SniffHarness.Read(body).VectorSizePoints);
        Assert.AreEqual(new SizeF(75, 150), SniffHarness.Read(Concat([0xEF, 0xBB, 0xBF], body)).VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_Utf16_IsReadWithEitherByteOrder()
    {
        string text = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><svg width=\"100\" height=\"200\" viewBox=\"0 0 1 1\"/>";

        Assert.AreEqual(new SizeF(75, 150), SniffHarness.Read(Utf16(text, bigEndian: false, bom: true)).VectorSizePoints);
        Assert.AreEqual(new SizeF(75, 150), SniffHarness.Read(Utf16(text, bigEndian: true, bom: true)).VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_Utf16WithoutAByteOrderMark_IsNotRecognized()
    {
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(Utf16("<svg/>", bigEndian: false, bom: false)));
        Assert.IsNull(SniffHarness.Identify(Utf16("<svg/>", bigEndian: false, bom: false)));
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void Svgz_IsInflatedToTheRootAndReadLikeSvg()
    {
        string text = "<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"2in\" height=\"1in\"><rect width=\"1\" height=\"1\"/></svg>";

        ImageInfo info = SniffHarness.Read(Gzip(text));

        Assert.AreEqual(ImageFormat.Svg, info.Format);
        Assert.AreEqual(new SizeF(144, 72), info.VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void Svgz_RootBeyondTheFirst64KiBOfDecompressedData_IsNotFound()
    {
        string padded = "<!--" + new string('x', 70_000) + "--><svg width=\"100\" height=\"100\"/>";
        string near = "<!--" + new string('x', 60_000) + "--><svg width=\"100\" height=\"100\"/>";

        Assert.IsNull(SniffHarness.Identify(Gzip(padded)));
        Assert.AreEqual(new SizeF(75, 75), SniffHarness.Read(Gzip(near)).VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void Svgz_AttributesBeyondTheInflatedLimit_AreIgnored()
    {
        // The root name is inside the first 64 KiB, but the attributes that follow it are not: the defaults apply.
        string text = "<svg " + new string(' ', 70_000) + " width=\"100\" height=\"100\"/>";

        ImageInfo info = SniffHarness.Read(Gzip(text));
        Assert.AreEqual(new SizeF(225, 112.5f), info.VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Svg_RootAfter64KiB_IsNotFoundAndLongPrologsInsideTheLimitAre()
    {
        string within = new string(' ', 60_000) + "<svg width=\"100\" height=\"100\"/>";
        string beyond = new string(' ', 70_000) + "<svg width=\"100\" height=\"100\"/>";

        Assert.AreEqual(new SizeF(75, 75), SniffHarness.Read(Svg(within)).VectorSizePoints);
        Assert.IsNull(SniffHarness.Identify(Svg(beyond)));
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Svg_TruncatedInsideTheRootTag_KeepsWhatWasRead()
    {
        // Cut in the middle of the second attribute: the first one counts, the broken one does not.
        Assert.AreEqual(new SizeF(75, 112.5f), SniffHarness.Read(Svg("<svg width=\"100\" height=\"20")).VectorSizePoints);
        Assert.AreEqual(new SizeF(225, 112.5f), SniffHarness.Read(Svg("<svg width=")).VectorSizePoints);
        Assert.IsNull(SniffHarness.Identify(Svg("<sv")));
        Assert.IsNull(SniffHarness.Identify(Svg("<svg")));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void Svg_VeryLongNumbers_DoNotOverflowOrLoop()
    {
        string digits = new('9', 5000);

        // Too large for a float: the default applies to that side, the other one is read normally.
        SizeF overflow = SvgSize("<svg width=\"" + digits + "\" height=\"1\"/>");
        Assert.AreEqual(225f, overflow.Width);
        Assert.AreEqual(0.75f, overflow.Height);
        SizeF size = SvgSize("<svg width=\"0." + digits + "\" height=\"" + digits + "e-4990\"/>");
        Assert.IsTrue(float.IsFinite(size.Width) && float.IsFinite(size.Height));
    }

    // ---- PICT ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Pict_Frame_GivesTheSizeInPointsAt72Dpi()
    {
        foreach (byte[] pict in new[] { Pict(0), Pict(512) })
        {
            ImageInfo info = SniffHarness.Read(pict);

            Assert.AreEqual(ImageFormat.Pict, info.Format);
            Assert.AreEqual(new SizeF(200, 100), info.VectorSizePoints);
            Assert.AreEqual(72.0, info.DpiX);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Pict_EmptyFrame_IsIdentifiedWithoutASize()
    {
        ImageInfo info = SniffHarness.Read(PictAt512());

        Assert.AreEqual(ImageFormat.Pict, info.Format);
        Assert.IsNull(info.VectorSizePoints);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Pict_Truncated_ReturnsFalse()
    {
        Assert.IsNull(SniffHarness.Identify(Pict(512)[..525]));
        Assert.IsNull(SniffHarness.Identify(Pict(0)[..13]));
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Svgz_GzipOfOneByteRuns_DoesNotExceedTheLimit()
    {
        // A compression bomb: 50 MB of spaces before the root deflates to a few KB; only 64 KiB are inflated.
        byte[] bomb = GzipBytes(Filled(50_000_000, (byte)' '), CompressionLevel.Optimal);

        Assert.IsTrue(bomb.Length < 100_000);
        Assert.IsNull(SniffHarness.Identify(bomb));
    }
}
