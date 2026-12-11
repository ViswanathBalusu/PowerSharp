// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of units, viewports and transforms of SVG (T14.06.03): lengths and their conversion to user units, the computed font size,
/// the viewBox transform for all alignments with meet and slice, nested viewports and their clip, and transform lists with
/// <c>transform-origin</c> (FR-IMG-502, FR-IMG-504, FR-IMG-505, FR-IMG-506, spec 14 sections 6.9.3 and 6.9.4). Expected values are
/// worked out by hand from the formulas of the specification.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-502")]
[Requirement("FR-IMG-504")]
[Requirement("FR-IMG-505")]
[Requirement("FR-IMG-506")]
public sealed class SvgViewportTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private const float Exact = 0f;

    private const float Tolerance = 1e-5f;

    private static (SvgDocument Document, Cascade Cascade) Load(string body, string rootAttributes = "")
    {
        string xml = $"<svg xmlns=\"{Ns}\" {rootAttributes}>{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        return (document, Cascade.Create(document, null, new CancellationCheckpoint(CancellationToken.None)));
    }

    private static (SvgElement Element, SvgStyle Style) Find(string body, string rootAttributes = "", string id = "r")
    {
        (SvgDocument document, Cascade cascade) = Load(body, rootAttributes);
        SvgElement element = document.GetElementById(id) ?? throw new AssertFailedException($"No element '{id}'.");
        return (element, cascade.GetStyle(element));
    }

    private static double FontSize(string body, string rootAttributes = "")
    {
        (_, SvgStyle style) = Find(body, rootAttributes);
        return SvgUnits.GetFontSize(style);
    }

    private static void AssertMatrix((float A, float B, float C, float D, float E, float F) expected, Matrix3x2 actual, float delta, string message)
    {
        Assert.AreEqual(expected.A, actual.M11, delta, message + " a");
        Assert.AreEqual(expected.B, actual.M12, delta, message + " b");
        Assert.AreEqual(expected.C, actual.M21, delta, message + " c");
        Assert.AreEqual(expected.D, actual.M22, delta, message + " d");
        Assert.AreEqual(expected.E, actual.M31, delta, message + " e");
        Assert.AreEqual(expected.F, actual.M32, delta, message + " f");
    }

    private static void AssertNoNegativeZero(Matrix3x2 matrix, string message)
    {
        foreach (float entry in (ReadOnlySpan<float>)[matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32])
        {
            Assert.AreNotEqual(int.MinValue, BitConverter.SingleToInt32Bits(entry), message);
        }
    }

    // ---- Lengths (FR-IMG-504) ----

    [TestMethod]
    [DataRow("10", 10.0, "None")]
    [DataRow("10px", 10.0, "Px")]
    [DataRow("1.5em", 1.5, "Em")]
    [DataRow(".5ex", 0.5, "Ex")]
    [DataRow("1e2mm", 100.0, "Mm")]
    [DataRow("1e2", 100.0, "None")]
    [DataRow("1E+1cm", 10.0, "Cm")]
    [DataRow("50%", 50.0, "Percent")]
    [DataRow("  5 ", 5.0, "None")]
    [DataRow(" 5pt\n", 5.0, "Pt")]
    [DataRow("-3in", -3.0, "In")]
    [DataRow("+4pc", 4.0, "Pc")]
    [DataRow("1EM", 1.0, "Em")]
    [DataRow("1.", 1.0, "None")]
    [DataRow("-.5e-1px", -0.05, "Px")]
    public void TryParse_Length_ReadsNumberAndUnit(string text, double value, string unitName)
    {
        bool parsed = SvgLength.TryParse(text, out SvgLength length);

        Assert.IsTrue(parsed, text);
        Assert.AreEqual(value, length.Value, 1e-12, text);
        Assert.AreEqual(Enum.Parse<SvgLengthUnit>(unitName), length.Unit, text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("abc")]
    [DataRow("1 cm")]
    [DataRow("10 px")]
    [DataRow("10pxx")]
    [DataRow("1e")]
    [DataRow("1e+")]
    [DataRow("10px 5")]
    [DataRow("10,5")]
    [DataRow("%")]
    [DataRow(".")]
    [DataRow("--1")]
    [DataRow("1e999")]
    [DataRow("1rem")]
    [DataRow("1%%")]
    public void TryParse_Length_Malformed_Fails(string text)
    {
        Assert.IsFalse(SvgLength.TryParse(text, out _), text);
    }

    [TestMethod]
    [DataRow("None", 1.0)]
    [DataRow("Px", 1.0)]
    [DataRow("In", 96.0)]
    [DataRow("Cm", 37.795275590551181)]
    [DataRow("Mm", 3.7795275590551181)]
    [DataRow("Pt", 1.3333333333333333)]
    [DataRow("Pc", 16.0)]
    public void Resolve_AbsoluteUnit_UsesSpecificationFactors(string unitName, double factor)
    {
        var context = new SvgLengthContext(20.0, 300.0, 400.0);

        double userUnits = context.Resolve(new SvgLength(2.0, Enum.Parse<SvgLengthUnit>(unitName)), SvgLengthAxis.X);

        Assert.AreEqual(2.0 * factor, userUnits, 1e-12);
    }

    [TestMethod]
    public void Resolve_FontRelativeUnits_UseFontSizeAndHalfOfItForExHeight()
    {
        var context = new SvgLengthContext(20.0, 300.0, 400.0);

        Assert.AreEqual(50.0, context.Resolve(new SvgLength(2.5, SvgLengthUnit.Em), SvgLengthAxis.X), 1e-12);
        Assert.AreEqual(25.0, context.Resolve(new SvgLength(2.5, SvgLengthUnit.Ex), SvgLengthAxis.Y), 1e-12);
    }

    [TestMethod]
    public void Resolve_Percentages_RefersToWidthHeightAndDiagonal()
    {
        var context = new SvgLengthContext(16.0, 300.0, 400.0);
        var length = new SvgLength(25.0, SvgLengthUnit.Percent);

        // sqrt((300^2 + 400^2) / 2) = sqrt(125000).
        Assert.AreEqual(75.0, context.Resolve(length, SvgLengthAxis.X), 1e-12);
        Assert.AreEqual(100.0, context.Resolve(length, SvgLengthAxis.Y), 1e-12);
        Assert.AreEqual(88.38834764831844, context.Resolve(length, SvgLengthAxis.Other), 1e-9);
        Assert.AreEqual(353.5533905932738, context.GetPercentageBase(SvgLengthAxis.Other), 1e-9);
    }

    [TestMethod]
    public void Resolve_Text_FallsBackWhenMissingOrInvalid()
    {
        var context = new SvgLengthContext(10.0, 200.0, 100.0);

        Assert.AreEqual(7.0, context.Resolve("7", SvgLengthAxis.X, -1.0), 1e-12);
        Assert.AreEqual(100.0, context.Resolve("50%", SvgLengthAxis.X, -1.0), 1e-12);
        Assert.AreEqual(-1.0, context.Resolve(null, SvgLengthAxis.X, -1.0), 1e-12);
        Assert.AreEqual(-1.0, context.Resolve("bogus", SvgLengthAxis.X, -1.0), 1e-12);
    }

    // ---- Font size (spec 14 section 6.9.3: 1 em is the font size of the element) ----

    [TestMethod]
    public void GetFontSize_NoDeclaration_IsMedium()
    {
        Assert.AreEqual(16.0, FontSize("<g id=\"r\"/>"), 1e-12);
    }

    [TestMethod]
    [DataRow("medium", 16.0)]
    [DataRow("xx-small", 9.6)]
    [DataRow("x-small", 12.0)]
    [DataRow("small", 14.222222222222221)]
    [DataRow("large", 19.2)]
    [DataRow("x-large", 24.0)]
    [DataRow("xx-large", 32.0)]
    [DataRow("xxx-large", 48.0)]
    [DataRow("LARGE", 19.2)]
    [DataRow("12", 12.0)]
    [DataRow("12pt", 16.0)]
    [DataRow("1in", 96.0)]
    [DataRow("2pc", 32.0)]
    [DataRow("2.54cm", 96.0)]
    [DataRow("25.4mm", 96.0)]
    [DataRow("0", 0.0)]
    [DataRow("150%", 24.0)]
    [DataRow("2em", 32.0)]
    [DataRow("3ex", 24.0)]
    [DataRow("larger", 19.2)]
    [DataRow("smaller", 13.333333333333334)]
    public void GetFontSize_Value_OnRootRefersToMedium(string value, double expected)
    {
        Assert.AreEqual(expected, FontSize("<g id=\"r\"/>", $"font-size=\"{value}\""), 1e-9, value);
    }

    [TestMethod]
    [DataRow("2em", 40.0)]
    [DataRow("150%", 30.0)]
    [DataRow("2ex", 20.0)]
    [DataRow("larger", 24.0)]
    [DataRow("smaller", 16.666666666666668)]
    [DataRow("30", 30.0)]
    [DataRow("inherit", 20.0)]
    [DataRow("bogus", 20.0)]
    [DataRow("-5", 20.0)]
    [DataRow("-1em", 20.0)]
    [DataRow("1 em", 20.0)]
    public void GetFontSize_Value_RefersToParent(string value, double expected)
    {
        double size = FontSize($"<g font-size=\"20\"><g id=\"r\" font-size=\"{value}\"/></g>");

        Assert.AreEqual(expected, size, 1e-9, value);
    }

    [TestMethod]
    public void GetFontSize_InheritedRelativeSize_DoesNotCompound()
    {
        // The child's 2em is 40; the grandchild inherits the declaration, whose value is relative to the child's parent.
        double grandchild = FontSize("<g font-size=\"20\"><g font-size=\"2em\"><g id=\"r\"/></g></g>");

        Assert.AreEqual(40.0, grandchild, 1e-12);
    }

    [TestMethod]
    public void GetFontSize_RelativeSizesAtEveryLevel_Compound()
    {
        // 1.5em on three nested elements: 16 x 1.5^3; the depth is folded without recursion.
        double size = FontSize("<g font-size=\"1.5em\"><g font-size=\"1.5em\"><g id=\"r\" font-size=\"1.5em\"/></g></g>");

        Assert.AreEqual(54.0, size, 1e-9);
    }

    [TestMethod]
    public void GetFontSize_DeepNesting_FollowsTheChainWithoutRecursion()
    {
        const int Levels = 100;
        var body = new StringBuilder();
        for (int i = 0; i < Levels - 1; i++)
        {
            body.Append("<g font-size=\"1.1em\">");
        }

        body.Append("<g id=\"r\" font-size=\"1.1em\"/>");
        for (int i = 0; i < Levels - 1; i++)
        {
            body.Append("</g>");
        }

        double size = FontSize(body.ToString());

        Assert.AreEqual(16.0 * Math.Pow(1.1, Levels), size, 16.0 * Math.Pow(1.1, Levels) * 1e-9);
    }

    [TestMethod]
    public void GetFontSize_StyleAttributeAndCascade_Win()
    {
        string body = "<style>#r { font-size: 3em }</style><g font-size=\"10\"><g id=\"r\" font-size=\"99\"/></g>";

        Assert.AreEqual(30.0, FontSize(body), 1e-12);
        Assert.AreEqual(20.0, FontSize("<g font-size=\"10\"><g id=\"r\" font-size=\"99\" style=\"font-size: 2em\"/></g>"), 1e-12);
    }

    [TestMethod]
    public void ForElement_Context_UsesTheComputedFontSize()
    {
        (_, SvgStyle style) = Find("<g font-size=\"8\"><g id=\"r\" font-size=\"2em\"/></g>");

        var context = SvgLengthContext.ForElement(style, 120.0, 60.0);

        Assert.AreEqual(16.0, context.FontSize, 1e-12);
        Assert.AreEqual(32.0, context.Resolve(new SvgLength(2.0, SvgLengthUnit.Em), SvgLengthAxis.X), 1e-12);
        Assert.AreEqual(60.0, context.Resolve(new SvgLength(100.0, SvgLengthUnit.Percent), SvgLengthAxis.Y), 1e-12);
    }

    // ---- viewBox and preserveAspectRatio (FR-IMG-505, spec 14 section 6.9.4) ----

    // viewBox (10, 5, 100, 50) into the viewport (20, 30, 200, 200): s_x = 2, s_y = 4. Meet: s = 2, so the content is 200 x 100 and
    // only y has free space (100): t_x = 20 - 10 x 2 = 0, t_y = 30 - 5 x 2 + k_y x 100 = 20 + 100 k_y.
    [TestMethod]
    [DataRow("xMinYMin", 0.0, 20.0)]
    [DataRow("xMidYMin", 0.0, 20.0)]
    [DataRow("xMaxYMin", 0.0, 20.0)]
    [DataRow("xMinYMid", 0.0, 70.0)]
    [DataRow("xMidYMid", 0.0, 70.0)]
    [DataRow("xMaxYMid", 0.0, 70.0)]
    [DataRow("xMinYMax", 0.0, 120.0)]
    [DataRow("xMidYMax", 0.0, 120.0)]
    [DataRow("xMaxYMax", 0.0, 120.0)]
    public void Create_Meet_AlignsOnTheAxisWithFreeSpace(string align, double tx, double ty)
    {
        SvgViewport viewport = Create(align + " meet");

        Assert.IsTrue(viewport.IsRenderable, align);
        AssertMatrix(((float)2, 0, 0, 2, (float)tx, (float)ty), viewport.Transform, Exact, align);
    }

    // Slice: s = 4, so the content is 400 x 200 and only x overflows (-200): t_x = 20 - 10 x 4 - 200 k_x = -20 - 200 k_x, t_y = 30 - 5 x 4 = 10.
    [TestMethod]
    [DataRow("xMinYMin", -20.0, 10.0)]
    [DataRow("xMidYMin", -120.0, 10.0)]
    [DataRow("xMaxYMin", -220.0, 10.0)]
    [DataRow("xMinYMid", -20.0, 10.0)]
    [DataRow("xMidYMid", -120.0, 10.0)]
    [DataRow("xMaxYMid", -220.0, 10.0)]
    [DataRow("xMinYMax", -20.0, 10.0)]
    [DataRow("xMidYMax", -120.0, 10.0)]
    [DataRow("xMaxYMax", -220.0, 10.0)]
    public void Create_Slice_AlignsOnTheAxisThatOverflows(string align, double tx, double ty)
    {
        SvgViewport viewport = Create(align + " slice");

        Assert.IsTrue(viewport.IsRenderable, align);
        AssertMatrix((4, 0, 0, 4, (float)tx, (float)ty), viewport.Transform, Exact, align);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("none meet")]
    [DataRow("none slice")]
    public void Create_None_ScalesEachAxisIndependently(string value)
    {
        // s_x = 2, s_y = 4; t_x = 20 - 10 x 2 = 0, t_y = 30 - 5 x 4 = 10.
        SvgViewport viewport = Create(value);

        AssertMatrix((2, 0, 0, 4, 0, 10), viewport.Transform, Exact, value);
        Assert.AreEqual(100.0, viewport.UserWidth);
        Assert.AreEqual(50.0, viewport.UserHeight);
    }

    [TestMethod]
    public void Create_MeetWithBothAxesFree_UsesTheSmallerFactor()
    {
        // viewBox 40 x 30 into 100 x 100 at the origin: s_x = 2.5, s_y = 3.3333; meet 2.5; free space in y = 100 - 75 = 25.
        var viewport = SvgViewport.Create(0, 0, 100, 100, new SvgViewBox(0, 0, 40, 30), new SvgAspectRatio(SvgAlign.XMidYMid, SvgMeetOrSlice.Meet), clips: false);

        AssertMatrix((2.5f, 0, 0, 2.5f, 0, 12.5f), viewport.Transform, Exact, "meet");
    }

    [TestMethod]
    public void Create_SliceWithBothAxesFree_UsesTheLargerFactor()
    {
        // The same boxes with slice: s = 100 / 30 = 3.3333; the content is 133.33 wide, so x overflows by 33.33 and is centred.
        var viewport = SvgViewport.Create(0, 0, 100, 100, new SvgViewBox(0, 0, 40, 30), new SvgAspectRatio(SvgAlign.XMidYMid, SvgMeetOrSlice.Slice), clips: false);

        AssertMatrix((10f / 3f, 0, 0, 10f / 3f, -50f / 3f, 0), viewport.Transform, Tolerance, "slice");
    }

    [TestMethod]
    public void Create_EqualRatios_AllAlignmentsGiveTheSameMatrix()
    {
        // 50 x 25 into 100 x 50: s = 2 on both axes and no free space; the viewBox origin maps to the viewport corner.
        foreach (SvgAlign align in Enum.GetValues<SvgAlign>())
        {
            foreach (SvgMeetOrSlice mode in Enum.GetValues<SvgMeetOrSlice>())
            {
                var viewport = SvgViewport.Create(7, 9, 100, 50, new SvgViewBox(-3, 4, 50, 25), new SvgAspectRatio(align, mode), clips: false);

                // t = e - v x s: 7 + 3 x 2 = 13 and 9 - 4 x 2 = 1.
                AssertMatrix((2, 0, 0, 2, 13, 1), viewport.Transform, Exact, align + " " + mode);
            }
        }
    }

    [TestMethod]
    public void Create_NoViewBox_TranslatesToTheViewportCorner()
    {
        var viewport = SvgViewport.Create(12, -4, 80, 60, null, new SvgAspectRatio(SvgAlign.XMaxYMax, SvgMeetOrSlice.Slice), clips: true);

        Assert.IsTrue(viewport.IsRenderable);
        AssertMatrix((1, 0, 0, 1, 12, -4), viewport.Transform, Exact, "translate");
        Assert.AreEqual(80.0, viewport.UserWidth);
        Assert.AreEqual(60.0, viewport.UserHeight);
        Assert.IsTrue(viewport.Clips);
        Assert.AreEqual(new RectangleF(12, -4, 80, 60), viewport.Bounds);
    }

    [TestMethod]
    public void Create_NegativeZeroOffset_IsStoredAsZero()
    {
        var viewport = SvgViewport.Create(-0.0, -0.0, 10, 10, null, SvgAspectRatio.Default, clips: false);

        AssertNoNegativeZero(viewport.Transform, "viewport");
        Assert.AreNotEqual(int.MinValue, BitConverter.SingleToInt32Bits(viewport.Bounds.X));
    }

    [TestMethod]
    [DataRow(0.0, 10.0)]
    [DataRow(10.0, 0.0)]
    [DataRow(-5.0, 10.0)]
    [DataRow(10.0, -5.0)]
    [DataRow(double.NaN, 10.0)]
    [DataRow(10.0, double.PositiveInfinity)]
    [DataRow(1e300, 10.0)]
    public void Create_ViewportWithoutAreaOrNotFinite_DisablesRendering(double width, double height)
    {
        var viewport = SvgViewport.Create(0, 0, width, height, new SvgViewBox(0, 0, 10, 10), SvgAspectRatio.Default, clips: false);

        Assert.IsFalse(viewport.IsRenderable);
        Assert.AreEqual(Matrix3x2.Identity, viewport.Transform);
    }

    [TestMethod]
    [DataRow(0.0, 10.0)]
    [DataRow(10.0, 0.0)]
    [DataRow(-10.0, 10.0)]
    [DataRow(10.0, -10.0)]
    public void Create_ViewBoxWithZeroOrNegativeSize_DisablesRendering(double width, double height)
    {
        var viewport = SvgViewport.Create(0, 0, 100, 100, new SvgViewBox(0, 0, width, height), SvgAspectRatio.Default, clips: false);

        Assert.IsFalse(viewport.IsRenderable);
    }

    [TestMethod]
    [DataRow("0 0 10 10", 0.0, 0.0, 10.0, 10.0)]
    [DataRow("0,0,10,10", 0.0, 0.0, 10.0, 10.0)]
    [DataRow("  0 , 0 , 10 , 10  ", 0.0, 0.0, 10.0, 10.0)]
    [DataRow("-5 -6 7.5 8.25", -5.0, -6.0, 7.5, 8.25)]
    [DataRow("1e1 0 .5 5.", 10.0, 0.0, 0.5, 5.0)]
    [DataRow("0-5 3 4", 0.0, -5.0, 3.0, 4.0)]
    [DataRow("0\t0\r\n10\n10", 0.0, 0.0, 10.0, 10.0)]
    [DataRow("0 0 0 10", 0.0, 0.0, 0.0, 10.0)]
    [DataRow("0 0 -3 10", 0.0, 0.0, -3.0, 10.0)]
    public void TryParse_ViewBox_ReadsFourNumbers(string text, double x, double y, double width, double height)
    {
        Assert.IsTrue(SvgViewBox.TryParse(text, out SvgViewBox viewBox), text);
        Assert.AreEqual(new SvgViewBox(x, y, width, height), viewBox, text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("0 0 10")]
    [DataRow("0 0 10 10 5")]
    [DataRow("0 0 10 10,")]
    [DataRow("0,,0 10 10")]
    [DataRow(",0 0 10 10")]
    [DataRow("a b c d")]
    [DataRow("0 0 10 10px")]
    [DataRow("0 0 1e999 10")]
    [DataRow("0 0 10%")]
    public void TryParse_ViewBox_Malformed_Fails(string text)
    {
        Assert.IsFalse(SvgViewBox.TryParse(text, out _), text);
    }

    [TestMethod]
    [DataRow("xMinYMin", "XMinYMin", "Meet")]
    [DataRow("xMidYMin slice", "XMidYMin", "Slice")]
    [DataRow("xMaxYMin meet", "XMaxYMin", "Meet")]
    [DataRow("xMinYMid", "XMinYMid", "Meet")]
    [DataRow("xMidYMid", "XMidYMid", "Meet")]
    [DataRow("xMaxYMid slice", "XMaxYMid", "Slice")]
    [DataRow("xMinYMax", "XMinYMax", "Meet")]
    [DataRow("xMidYMax slice", "XMidYMax", "Slice")]
    [DataRow("xMaxYMax", "XMaxYMax", "Meet")]
    [DataRow("none", "None", "Meet")]
    [DataRow("none slice", "None", "Slice")]
    [DataRow("  defer   xMaxYMax \n slice ", "XMaxYMax", "Slice")]
    public void TryParse_AspectRatio_ReadsAlignmentAndMode(string text, string alignName, string modeName)
    {
        Assert.IsTrue(SvgAspectRatio.TryParse(text, out SvgAspectRatio value), text);
        Assert.AreEqual(new SvgAspectRatio(Enum.Parse<SvgAlign>(alignName), Enum.Parse<SvgMeetOrSlice>(modeName)), value, text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("defer")]
    [DataRow("xMidYMid foo")]
    [DataRow("xMidYMid meet slice")]
    [DataRow("XMidYMid")]
    [DataRow("xmidymid")]
    [DataRow("xMidYMid,meet")]
    [DataRow("meet")]
    [DataRow("defer defer xMidYMid")]
    public void TryParse_AspectRatio_Malformed_FailsWithTheDefault(string text)
    {
        Assert.IsFalse(SvgAspectRatio.TryParse(text, out SvgAspectRatio value), text);
        Assert.AreEqual(SvgAspectRatio.Default, value, text);
        Assert.AreEqual(new SvgAspectRatio(SvgAlign.XMidYMid, SvgMeetOrSlice.Meet), SvgAspectRatio.Default);
    }

    [TestMethod]
    [DataRow("svg")]
    [DataRow("symbol")]
    [DataRow("image")]
    [DataRow("marker")]
    [DataRow("pattern")]
    public void GetViewBox_ElementsThatEstablishViewports_FeedTheViewportTransform(string name)
    {
        (SvgElement element, _) = Find($"<{name} id=\"r\" viewBox=\"0 0 24 24\" preserveAspectRatio=\"xMinYMax slice\"/>");

        var viewport = SvgViewport.Create(0, 0, 48, 24, SvgViewport.GetViewBox(element), SvgViewport.GetAspectRatio(element), clips: true);

        // s_x = 2, s_y = 1; slice: s = 2; free space in y = 24 - 24 x 2 = -24, aligned to yMax: t_y = -24.
        AssertMatrix((2, 0, 0, 2, 0, -24), viewport.Transform, Exact, name);
    }

    [TestMethod]
    public void GetViewBox_MalformedOrAbsent_IsNullAndTheAspectRatioDefaults()
    {
        (SvgElement bad, _) = Find("<symbol id=\"r\" viewBox=\"0 0 10\" preserveAspectRatio=\"bogus\"/>");
        (SvgElement none, _) = Find("<symbol id=\"r\"/>");

        Assert.IsNull(SvgViewport.GetViewBox(bad));
        Assert.AreEqual(SvgAspectRatio.Default, SvgViewport.GetAspectRatio(bad));
        Assert.IsNull(SvgViewport.GetViewBox(none));
        Assert.AreEqual(SvgAspectRatio.Default, SvgViewport.GetAspectRatio(none));
    }

    // ---- Nested viewports and clipping (spec 14 section 6.9.1, FR-IMG-502) ----

    [TestMethod]
    public void ForNestedSvg_PercentagesRefersToTheEnclosingViewport()
    {
        (SvgElement element, SvgStyle style) = Find("<svg id=\"r\" x=\"10%\" y=\"5\" width=\"50%\" height=\"25%\" viewBox=\"0 0 100 50\"/>");
        var context = new SvgLengthContext(16.0, 400.0, 200.0);

        var viewport = SvgViewport.ForNestedSvg(element, style, context);

        // x = 40, y = 5, 200 x 50; s_x = 2, s_y = 1, meet: s = 1; free space in x = 200 - 100 = 100, centred: t_x = 40 + 50.
        Assert.IsTrue(viewport.IsRenderable);
        Assert.AreEqual(new RectangleF(40, 5, 200, 50), viewport.Bounds);
        AssertMatrix((1, 0, 0, 1, 90, 5), viewport.Transform, Exact, "nested");
        Assert.AreEqual(100.0, viewport.UserWidth);
        Assert.AreEqual(50.0, viewport.UserHeight);
        Assert.IsTrue(viewport.Clips, "the user-agent style sheet gives svg overflow: hidden");
    }

    [TestMethod]
    public void ForNestedSvg_NoPositionOrSize_FillsTheEnclosingViewport()
    {
        (SvgElement element, SvgStyle style) = Find("<svg id=\"r\"/>");

        var viewport = SvgViewport.ForNestedSvg(element, style, new SvgLengthContext(16.0, 300.0, 150.0));

        Assert.AreEqual(new RectangleF(0, 0, 300, 150), viewport.Bounds);
        AssertMatrix((1, 0, 0, 1, 0, 0), viewport.Transform, Exact, "default");
    }

    [TestMethod]
    public void ForNestedSvg_LengthsWithUnits_ResolveInUserUnits()
    {
        (SvgElement element, SvgStyle style) = Find("<svg id=\"r\" font-size=\"10\" x=\"1in\" y=\"2em\" width=\"25.4mm\" height=\"6pc\"/>");
        var context = SvgLengthContext.ForElement(style, 500.0, 500.0);

        var viewport = SvgViewport.ForNestedSvg(element, style, context);

        Assert.AreEqual(new RectangleF(96, 20, 96, 96), viewport.Bounds);
        AssertMatrix((1, 0, 0, 1, 96, 20), viewport.Transform, Exact, "units");
    }

    [TestMethod]
    [DataRow("width=\"0\"")]
    [DataRow("height=\"0\"")]
    [DataRow("width=\"-10\"")]
    [DataRow("height=\"-1\"")]
    [DataRow("viewBox=\"0 0 0 10\"")]
    [DataRow("viewBox=\"0 0 10 -10\"")]
    public void ForNestedSvg_ZeroOrNegativeSize_DisablesRendering(string attribute)
    {
        (SvgElement element, SvgStyle style) = Find($"<svg id=\"r\" {attribute}/>");

        var viewport = SvgViewport.ForNestedSvg(element, style, new SvgLengthContext(16.0, 100.0, 100.0));

        Assert.IsFalse(viewport.IsRenderable, attribute);
    }

    [TestMethod]
    [DataRow("", true)]
    [DataRow("overflow=\"hidden\"", true)]
    [DataRow("overflow=\"scroll\"", true)]
    [DataRow("overflow=\"visible\"", false)]
    [DataRow("overflow=\"auto\"", false)]
    [DataRow("style=\"overflow: visible\"", false)]
    [DataRow("style=\"overflow: clip\"", true)]
    [DataRow("overflow=\"visible\" style=\"overflow: hidden\"", true)]
    public void ForNestedSvg_Overflow_ClipsUnlessVisibleOrAuto(string attributes, bool clips)
    {
        (SvgElement element, SvgStyle style) = Find($"<svg id=\"r\" width=\"10\" height=\"10\" {attributes}/>");

        var viewport = SvgViewport.ForNestedSvg(element, style, new SvgLengthContext(16.0, 100.0, 100.0));

        Assert.AreEqual(clips, viewport.Clips, attributes);
    }

    [TestMethod]
    [DataRow("visible", false)]
    [DataRow("auto", false)]
    [DataRow(" AUTO ", false)]
    [DataRow("hidden", true)]
    [DataRow("scroll", true)]
    [DataRow("clip", true)]
    public void ClipsOverflow_Value_MatchesTheSpecification(string value, bool clips)
    {
        Assert.AreEqual(clips, SvgViewport.ClipsOverflow(value), value);
    }

    [TestMethod]
    public void ForRoot_UsesTheImageSizeAndTheViewBox()
    {
        (SvgElement root, SvgStyle style) = Find(string.Empty, "id=\"r\" viewBox=\"0 0 50 50\" preserveAspectRatio=\"xMinYMid\"");

        var viewport = SvgViewport.ForRoot(root, style, 200, 100);

        // s = 2 (meet), content 100 x 100 in 200 x 100: t_x = 0 (xMin), t_y = 0.
        AssertMatrix((2, 0, 0, 2, 0, 0), viewport.Transform, Exact, "root");
        Assert.AreEqual(50.0, viewport.UserWidth);
        Assert.IsTrue(viewport.Clips);
    }

    // ---- Transform lists (FR-IMG-506) ----

    [TestMethod]
    [DataRow("", 1f, 0f, 0f, 1f, 0f, 0f)]
    [DataRow("   \n\t ", 1f, 0f, 0f, 1f, 0f, 0f)]
    [DataRow("matrix(1 2 3 4 5 6)", 1f, 2f, 3f, 4f, 5f, 6f)]
    [DataRow("matrix(1,2,3,4,5,6)", 1f, 2f, 3f, 4f, 5f, 6f)]
    [DataRow("matrix(-1.5e1 .5 0 1 2e-1 -.25)", -15f, 0.5f, 0f, 1f, 0.2f, -0.25f)]
    [DataRow("translate(10)", 1f, 0f, 0f, 1f, 10f, 0f)]
    [DataRow("translate(10,20)", 1f, 0f, 0f, 1f, 10f, 20f)]
    [DataRow("translate(10 -20)", 1f, 0f, 0f, 1f, 10f, -20f)]
    [DataRow("translate(10-5)", 1f, 0f, 0f, 1f, 10f, -5f)]
    [DataRow("translate(1.5.5)", 1f, 0f, 0f, 1f, 1.5f, 0.5f)]
    [DataRow("translate( 3 , 4 )", 1f, 0f, 0f, 1f, 3f, 4f)]
    [DataRow("translate (3 4)", 1f, 0f, 0f, 1f, 3f, 4f)]
    [DataRow("scale(2)", 2f, 0f, 0f, 2f, 0f, 0f)]
    [DataRow("scale(2,3)", 2f, 0f, 0f, 3f, 0f, 0f)]
    [DataRow("scale(-1 1)", -1f, 0f, 0f, 1f, 0f, 0f)]
    [DataRow("skewX(45)", 1f, 0f, 1f, 1f, 0f, 0f)]
    [DataRow("skewX(-45)", 1f, 0f, -1f, 1f, 0f, 0f)]
    [DataRow("skewY(45)", 1f, 1f, 0f, 1f, 0f, 0f)]
    [DataRow("skewX(0)", 1f, 0f, 0f, 1f, 0f, 0f)]
    [DataRow("skewY(180)", 1f, 0f, 0f, 1f, 0f, 0f)]
    [DataRow("rotate(30)", 0.8660254f, 0.5f, -0.5f, 0.8660254f, 0f, 0f)]
    [DataRow("rotate(-30)", 0.8660254f, -0.5f, 0.5f, 0.8660254f, 0f, 0f)]
    [DataRow("rotate(45)", 0.70710678f, 0.70710678f, -0.70710678f, 0.70710678f, 0f, 0f)]
    [DataRow("rotate(390)", 0.8660254f, 0.5f, -0.5f, 0.8660254f, 0f, 0f)]
    [DataRow("rotate(90 10 20)", 0f, 1f, -1f, 0f, 30f, 10f)]
    [DataRow("rotate(180 5 5)", -1f, 0f, 0f, -1f, 10f, 10f)]
    [DataRow("rotate(90,10,20)", 0f, 1f, -1f, 0f, 30f, 10f)]
    public void TryParse_Transform_BuildsTheMatrix(string text, float a, float b, float c, float d, float e, float f)
    {
        bool parsed = SvgTransformList.TryParse(text, out Matrix3x2 matrix);

        Assert.IsTrue(parsed, text);
        AssertMatrix((a, b, c, d, e, f), matrix, Tolerance, text);
    }

    [TestMethod]
    [DataRow("rotate(90)", 0f, 1f, -1f, 0f)]
    [DataRow("rotate(180)", -1f, 0f, 0f, -1f)]
    [DataRow("rotate(270)", 0f, -1f, 1f, 0f)]
    [DataRow("rotate(-90)", 0f, -1f, 1f, 0f)]
    [DataRow("rotate(-270)", 0f, 1f, -1f, 0f)]
    [DataRow("rotate(360)", 1f, 0f, 0f, 1f)]
    [DataRow("rotate(450)", 0f, 1f, -1f, 0f)]
    [DataRow("rotate(0)", 1f, 0f, 0f, 1f)]
    [DataRow("rotate(-0)", 1f, 0f, 0f, 1f)]
    [DataRow("rotate(720)", 1f, 0f, 0f, 1f)]
    [DataRow("rotate(-360)", 1f, 0f, 0f, 1f)]
    public void TryParse_RotationByMultiplesOf90_IsExact(string text, float a, float b, float c, float d)
    {
        Assert.IsTrue(SvgTransformList.TryParse(text, out Matrix3x2 matrix), text);

        AssertMatrix((a, b, c, d, 0, 0), matrix, Exact, text);
        AssertNoNegativeZero(matrix, text);
    }

    [TestMethod]
    [DataRow("translate(10,20) scale(2)", 2f, 0f, 0f, 2f, 10f, 20f)]
    [DataRow("scale(2) translate(10,20)", 2f, 0f, 0f, 2f, 20f, 40f)]
    [DataRow("rotate(90) translate(10 0)", 0f, 1f, -1f, 0f, 0f, 10f)]
    [DataRow("translate(10 0) rotate(90)", 0f, 1f, -1f, 0f, 10f, 0f)]
    [DataRow("translate(10,20),scale(2)", 2f, 0f, 0f, 2f, 10f, 20f)]
    [DataRow("translate(10,20)scale(2)", 2f, 0f, 0f, 2f, 10f, 20f)]
    [DataRow("  translate(10 20)  ,  scale(2)  ", 2f, 0f, 0f, 2f, 10f, 20f)]
    [DataRow("translate(5) translate(5) translate(5)", 1f, 0f, 0f, 1f, 15f, 0f)]
    [DataRow("matrix(2 0 0 2 0 0) matrix(1 0 0 1 3 4)", 2f, 0f, 0f, 2f, 6f, 8f)]
    [DataRow("scale(1e30) scale(1e-30)", 1f, 0f, 0f, 1f, 0f, 0f)]
    public void TryParse_TransformList_AppliesFunctionsFromRightToLeft(string text, float a, float b, float c, float d, float e, float f)
    {
        Assert.IsTrue(SvgTransformList.TryParse(text, out Matrix3x2 matrix), text);

        AssertMatrix((a, b, c, d, e, f), matrix, Tolerance, text);
    }

    [TestMethod]
    [DataRow("rotate(0.25turn)", 0f, 1f, -1f, 0f)]
    [DataRow("rotate(100grad)", 0f, 1f, -1f, 0f)]
    [DataRow("rotate(90deg)", 0f, 1f, -1f, 0f)]
    [DataRow("rotate(1.5707963267948966rad)", 0f, 1f, -1f, 0f)]
    [DataRow("ROTATE(90DEG)", 0f, 1f, -1f, 0f)]
    public void TryParse_AngleUnits_ConvertToDegrees(string text, float a, float b, float c, float d)
    {
        Assert.IsTrue(SvgTransformList.TryParse(text, out Matrix3x2 matrix), text);

        AssertMatrix((a, b, c, d, 0, 0), matrix, Tolerance, text);
    }

    [TestMethod]
    [DataRow("translate(1in 6pc)", 96f, 96f)]
    [DataRow("translate(10px)", 10f, 0f)]
    [DataRow("translate(12pt, 2.54cm)", 16f, 96f)]
    [DataRow("translate(25.4mm)", 96f, 0f)]
    public void TryParse_TranslateWithAbsoluteUnits_ConvertsToUserUnits(string text, float tx, float ty)
    {
        Assert.IsTrue(SvgTransformList.TryParse(text, out Matrix3x2 matrix), text);

        AssertMatrix((1, 0, 0, 1, tx, ty), matrix, Tolerance, text);
    }

    [TestMethod]
    [DataRow("translate")]
    [DataRow("translate(")]
    [DataRow("translate()")]
    [DataRow("translate( )")]
    [DataRow("translate(1")]
    [DataRow("translate(1,)")]
    [DataRow("translate(,1)")]
    [DataRow("translate(1,,2)")]
    [DataRow("translate(1,2,3)")]
    [DataRow("translate(1))")]
    [DataRow("translate(a)")]
    [DataRow("translate(1em)")]
    [DataRow("translate(1ex)")]
    [DataRow("translate(10%)")]
    [DataRow("translate(1e999)")]
    [DataRow("scale()")]
    [DataRow("scale(1,2,3)")]
    [DataRow("scale(2x)")]
    [DataRow("rotate()")]
    [DataRow("rotate(1,2)")]
    [DataRow("rotate(1 2 3 4)")]
    [DataRow("rotate(10foo)")]
    [DataRow("rotate(90 10px 20px 5)")]
    [DataRow("skewX()")]
    [DataRow("skewX(1 2)")]
    [DataRow("skewX(90)")]
    [DataRow("skewX(-90)")]
    [DataRow("skewY(270)")]
    [DataRow("matrix(1 2 3 4 5)")]
    [DataRow("matrix(1 2 3 4 5 6 7)")]
    [DataRow("matrix(1 2 3 4 5 6px)")]
    [DataRow("foo(1)")]
    [DataRow("(1)")]
    [DataRow("1 2 3")]
    [DataRow("translate(1) x")]
    [DataRow("translate(1) ,")]
    [DataRow(", translate(1)")]
    [DataRow("translate(1),,scale(2)")]
    [DataRow("translate 1 2")]
    [DataRow("scale(1e30) scale(1e30)")]
    [DataRow("scale(1e300)")]
    [DataRow("translate(1) bogus(2)")]
    public void TryParse_MalformedTransform_FailsWithTheIdentity(string text)
    {
        bool parsed = SvgTransformList.TryParse(text, out Matrix3x2 matrix);

        Assert.IsFalse(parsed, text);
        Assert.AreEqual(Matrix3x2.Identity, matrix, text);
    }

    [TestMethod]
    public void TryParse_SingularMatrix_IsValid()
    {
        Assert.IsTrue(SvgTransformList.TryParse("scale(0)", out Matrix3x2 matrix));

        AssertMatrix((0, 0, 0, 0, 0, 0), matrix, Exact, "scale(0)");
    }

    [TestMethod]
    public void TryParse_ManyFunctions_ParsesInOnePass()
    {
        string text = string.Concat(Enumerable.Repeat("translate(1) ", 20000));

        Assert.IsTrue(SvgTransformList.TryParse(text, out Matrix3x2 matrix));
        Assert.AreEqual(20000f, matrix.M31, 0f);
    }

    [TestMethod]
    public void TryParse_WithOrigin_AppliesTheListAboutIt()
    {
        // T(10, 20) x R(90) x T(-10, -20): the same as rotate(90 10 20).
        Assert.IsTrue(SvgTransformList.TryParse("rotate(90)", 10, 20, out Matrix3x2 rotation));
        // 2 (p - 5) + 5 = 2 p - 5.
        Assert.IsTrue(SvgTransformList.TryParse("scale(2)", 5, 5, out Matrix3x2 scale));
        Assert.IsTrue(SvgTransformList.TryParse(string.Empty, 5, 5, out Matrix3x2 empty));
        Assert.IsFalse(SvgTransformList.TryParse("bogus", 5, 5, out Matrix3x2 bad));

        AssertMatrix((0, 1, -1, 0, 30, 10), rotation, Exact, "rotate");
        AssertMatrix((2, 0, 0, 2, -5, -5), scale, Exact, "scale");
        Assert.AreEqual(Matrix3x2.Identity, empty);
        Assert.AreEqual(Matrix3x2.Identity, bad);
    }

    // ---- transform-origin (SVG 2) ----

    [TestMethod]
    [DataRow("0 0", 0.0, 0.0)]
    [DataRow("0", 0.0, 50.0)]
    [DataRow("50% 50%", 100.0, 50.0)]
    [DataRow("25% 10%", 50.0, 10.0)]
    [DataRow("left top", 0.0, 0.0)]
    [DataRow("top left", 0.0, 0.0)]
    [DataRow("right bottom", 200.0, 100.0)]
    [DataRow("bottom right", 200.0, 100.0)]
    [DataRow("center center", 100.0, 50.0)]
    [DataRow("center", 100.0, 50.0)]
    [DataRow("top", 100.0, 0.0)]
    [DataRow("bottom", 100.0, 100.0)]
    [DataRow("left", 0.0, 50.0)]
    [DataRow("right", 200.0, 50.0)]
    [DataRow("top center", 100.0, 0.0)]
    [DataRow("center bottom", 100.0, 100.0)]
    [DataRow("10", 10.0, 50.0)]
    [DataRow("10px", 10.0, 50.0)]
    [DataRow("10px 20px", 10.0, 20.0)]
    [DataRow("2em 1ex", 20.0, 5.0)]
    [DataRow("1in 6pc", 96.0, 96.0)]
    [DataRow("left 10px", 0.0, 10.0)]
    [DataRow("50% top", 100.0, 0.0)]
    [DataRow("right 25%", 200.0, 25.0)]
    [DataRow("center top 5px", 100.0, 0.0)]
    [DataRow("10px 20px 30px", 10.0, 20.0)]
    [DataRow("  LEFT   TOP  ", 0.0, 0.0)]
    [DataRow("-10px -5%", -10.0, -5.0)]
    public void TryResolveOrigin_Value_RefersToTheReferenceBox(string text, double x, double y)
    {
        var context = new SvgLengthContext(10.0, 200.0, 100.0);

        bool resolved = SvgTransformList.TryResolveOrigin(text, context, 0, 0, 200, 100, out double originX, out double originY);

        Assert.IsTrue(resolved, text);
        Assert.AreEqual(x, originX, 1e-9, text);
        Assert.AreEqual(y, originY, 1e-9, text);
    }

    [TestMethod]
    public void TryResolveOrigin_BoxNotAtTheOrigin_OffsetsPercentagesAndKeywords()
    {
        var context = new SvgLengthContext(10.0, 200.0, 100.0);

        Assert.IsTrue(SvgTransformList.TryResolveOrigin("50% 100%", context, 10, 20, 40, 60, out double x, out double y));

        Assert.AreEqual(30.0, x, 1e-12);
        Assert.AreEqual(80.0, y, 1e-12);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("foo")]
    [DataRow("left left")]
    [DataRow("top top")]
    [DataRow("10px left")]
    [DataRow("top 50%")]
    [DataRow("1 2 3 4")]
    [DataRow("10px 20px 30%")]
    [DataRow("10px 20px left")]
    [DataRow("10px,20px")]
    [DataRow("10px20px")]
    [DataRow("left, top")]
    public void TryResolveOrigin_Invalid_Fails(string text)
    {
        var context = new SvgLengthContext(10.0, 200.0, 100.0);

        bool resolved = SvgTransformList.TryResolveOrigin(text, context, 0, 0, 200, 100, out _, out _);

        Assert.IsFalse(resolved, text);
    }

    [TestMethod]
    public void TryGetElementTransform_NoAttribute_IsTheIdentity()
    {
        (SvgElement element, SvgStyle style) = Find("<g id=\"r\" style=\"transform-origin: 10px 10px\"/>");

        bool valid = SvgTransformList.TryGetElementTransform(element, style, new SvgLengthContext(16.0, 100.0, 100.0), out Matrix3x2 transform);

        Assert.IsTrue(valid);
        Assert.AreEqual(Matrix3x2.Identity, transform);
    }

    [TestMethod]
    public void TryGetElementTransform_DefaultOrigin_IsTheZeroOrigin()
    {
        (SvgElement element, SvgStyle style) = Find("<g id=\"r\" transform=\"scale(2)\"/>");

        Assert.IsTrue(SvgTransformList.TryGetElementTransform(element, style, new SvgLengthContext(16.0, 100.0, 100.0), out Matrix3x2 transform));

        AssertMatrix((2, 0, 0, 2, 0, 0), transform, Exact, "default origin");
    }

    [TestMethod]
    public void TryGetElementTransform_StyleOrigin_AppliesAboutIt()
    {
        (SvgElement element, SvgStyle style) = Find("<g id=\"r\" transform=\"rotate(90)\" style=\"transform-origin: 10px 20px\"/>");

        Assert.IsTrue(SvgTransformList.TryGetElementTransform(element, style, new SvgLengthContext(16.0, 100.0, 100.0), out Matrix3x2 transform));

        AssertMatrix((0, 1, -1, 0, 30, 10), transform, Exact, "style origin");
    }

    [TestMethod]
    public void TryGetElementTransform_PercentageOrigin_RefersToTheViewBoxSize()
    {
        (SvgElement element, SvgStyle style) = Find("<g id=\"r\" transform=\"scale(2)\" transform-origin=\"50% 50%\"/>");

        Assert.IsTrue(SvgTransformList.TryGetElementTransform(element, style, new SvgLengthContext(16.0, 100.0, 60.0), out Matrix3x2 transform));

        // 2 (p - (50, 30)) + (50, 30) = 2 p - (50, 30).
        AssertMatrix((2, 0, 0, 2, -50, -30), transform, Exact, "percentage origin");
    }

    [TestMethod]
    public void TryGetElementTransform_EmOrigin_UsesTheElementsFontSize()
    {
        (SvgElement element, SvgStyle style) = Find("<g id=\"r\" font-size=\"5\" transform=\"scale(3)\" style=\"transform-origin: 2em 0\"/>");
        var context = SvgLengthContext.ForElement(style, 100.0, 100.0);

        Assert.IsTrue(SvgTransformList.TryGetElementTransform(element, style, context, out Matrix3x2 transform));

        // 3 (p - (10, 0)) + (10, 0) = 3 p - (20, 0).
        AssertMatrix((3, 0, 0, 3, -20, 0), transform, Exact, "em origin");
    }

    [TestMethod]
    public void TryGetElementTransform_InvalidOrigin_FallsBackToTheInitialValue()
    {
        (SvgElement element, SvgStyle style) = Find("<g id=\"r\" transform=\"scale(2)\" style=\"transform-origin: banana\"/>");

        Assert.IsTrue(SvgTransformList.TryGetElementTransform(element, style, new SvgLengthContext(16.0, 100.0, 100.0), out Matrix3x2 transform));

        AssertMatrix((2, 0, 0, 2, 0, 0), transform, Exact, "invalid origin");
    }

    [TestMethod]
    public void TryGetElementTransform_MalformedTransform_ReportsFalseWithTheIdentity()
    {
        (SvgElement element, SvgStyle style) = Find("<g id=\"r\" transform=\"scale(2) bogus\"/>");

        bool valid = SvgTransformList.TryGetElementTransform(element, style, new SvgLengthContext(16.0, 100.0, 100.0), out Matrix3x2 transform);

        Assert.IsFalse(valid);
        Assert.AreEqual(Matrix3x2.Identity, transform);
    }

    [TestMethod]
    public void TryGetElementTransform_OriginIsNotInherited()
    {
        (SvgElement element, SvgStyle style) = Find("<g style=\"transform-origin: 10px 10px\"><g id=\"r\" transform=\"scale(2)\"/></g>");

        Assert.IsTrue(SvgTransformList.TryGetElementTransform(element, style, new SvgLengthContext(16.0, 100.0, 100.0), out Matrix3x2 transform));

        AssertMatrix((2, 0, 0, 2, 0, 0), transform, Exact, "not inherited");
    }

    private static SvgViewport Create(string preserveAspectRatio)
    {
        Assert.IsTrue(SvgAspectRatio.TryParse(preserveAspectRatio, out SvgAspectRatio aspectRatio), preserveAspectRatio);
        return SvgViewport.Create(20, 30, 200, 200, new SvgViewBox(10, 5, 100, 50), aspectRatio, clips: false);
    }
}
