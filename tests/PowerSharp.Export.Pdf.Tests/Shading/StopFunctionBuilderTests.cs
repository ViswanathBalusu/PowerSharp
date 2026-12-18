// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Tests of the stop functions (T27.06.01, spec 27 FR-PDF-112, FR-PDF-113, FR-PDF-120): two stops make one type 2 function, more make a
/// type 3 stitching function with <c>/Bounds</c> and <c>/Encode</c>, equal offsets make a zero-width segment, the end colors are padded to
/// offsets 0 and 1, and functions are interned by structure. The expected dictionaries are written by hand from ISO 32000-2 Tables 38 and
/// 40 and the compact form of the value writer; no expected value comes from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class StopFunctionBuilderTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    private static GradientStops Stops(params (float Offset, ColorF Color)[] stops)
    {
        return GradientStops.Create([.. stops.Select(static s => new GradientStop(s.Offset, s.Color))]);
    }

    // Runs a function over a builder and returns what it returned with the objects written.
    private static (T Result, WrittenObjects Objects) Run<T>(Func<StopFunctionBuilder, T> action)
    {
        T result = default!;
        var objects = WrittenObjects.Capture(writer => result = action(new StopFunctionBuilder(writer)));
        return (result, objects);
    }

    private static string Exponential(string c0, string c1)
    {
        return "<</FunctionType 2/Domain[0 1]/C0[" + c0 + "]/C1[" + c1 + "]/N 1>>";
    }

    private static string Stitching(string functions, string bounds, int segments)
    {
        string encode = string.Join(' ', Enumerable.Repeat("0 1", segments));
        return "<</FunctionType 3/Domain[0 1]/Functions[" + functions + "]/Bounds[" + bounds + "]/Encode[" + encode + "]>>";
    }

    [GeneratedRegex(@"/C([01])\[([^\]]*)\]")]
    private static partial Regex EndValues();

    // The (C0, C1) pair of a type 2 function body.
    private static (string C0, string C1) EndsOf(string body)
    {
        MatchCollection matches = EndValues().Matches(body);
        Assert.HasCount(2, matches);
        return (matches[0].Groups[2].Value, matches[1].Groups[2].Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void TwoStops_AreOneType2Function()
    {
        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0f, s_red), (1f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(3, function);
        Assert.AreEqual(1, objects.Count);
        Assert.AreEqual(Exponential("1 0 0", "0 0 1"), objects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void ThreeStops_AreAStitchingFunctionOfTwoType2Functions()
    {
        (int function, WrittenObjects objects) = Run(
            b => b.GetColorFunction(Stops((0f, s_red), (0.25f, s_green), (1f, s_blue)), AlphaInterpolation.Straight));

        // FR-PDF-022: the function that the shading names comes first, then its segments in order.
        Assert.AreEqual(3, function);
        Assert.AreEqual(3, objects.Count);
        Assert.AreEqual(Stitching("4 0 R 5 0 R", "0.25", 2), objects[3]);
        Assert.AreEqual(Exponential("1 0 0", "0 1 0"), objects[4]);
        Assert.AreEqual(Exponential("0 1 0", "0 0 1"), objects[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void TenStops_HaveNineSegmentsAndEightBounds()
    {
        // Stop i is at offset 0.1 i for i = 0..8 and at 1 for the last, with red i / 16: exact binary fractions, so the text is exact.
        var stops = new (float, ColorF)[10];
        for (int i = 0; i < 9; i++)
        {
            stops[i] = (i / 10f, new ColorF(i / 16f, 0f, 0f, 1f));
        }

        stops[9] = (1f, new ColorF(9f / 16f, 0f, 0f, 1f));
        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops(stops), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(3, function);
        Assert.AreEqual(10, objects.Count);
        Assert.AreEqual(Stitching(string.Join(' ', Enumerable.Range(4, 9).Select(static n => n.ToString(CultureInfo.InvariantCulture) + " 0 R")), "0.1 0.2 0.3 0.4 0.5 0.6 0.7 0.8", 9), objects[3]);
        for (int i = 0; i < 9; i++)
        {
            string from = (i * 0.0625).ToString("0.####", CultureInfo.InvariantCulture) + " 0 0";
            string to = ((i + 1) * 0.0625).ToString("0.####", CultureInfo.InvariantCulture) + " 0 0";
            Assert.AreEqual(Exponential(from, to), objects[4 + i], "segment " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void DuplicateOffsets_MakeAZeroWidthSegment()
    {
        // Red up to 0.5, blue from 0.5: the bounds repeat 0.5, and the segment between them goes from red to blue over no width.
        (int function, WrittenObjects objects) = Run(
            b => b.GetColorFunction(Stops((0f, s_red), (0.5f, s_red), (0.5f, s_blue), (1f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(3, function);
        Assert.AreEqual(Stitching("4 0 R 5 0 R 6 0 R", "0.5 0.5", 3), objects[3]);
        Assert.AreEqual(Exponential("1 0 0", "1 0 0"), objects[4]);
        Assert.AreEqual(Exponential("1 0 0", "0 0 1"), objects[5]);
        Assert.AreEqual(Exponential("0 0 1", "0 0 1"), objects[6]);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void HardStopWithoutOuterStops_IsPaddedOnBothSides()
    {
        // Two stops at 0.5 are padded to 0 and 1, so the red holds before the edge and the blue after it.
        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0.5f, s_red), (0.5f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Stitching("4 0 R 5 0 R 6 0 R", "0.5 0.5", 3), objects[function]);
        Assert.AreEqual(Exponential("1 0 0", "1 0 0"), objects[4]);
        Assert.AreEqual(Exponential("1 0 0", "0 0 1"), objects[5]);
        Assert.AreEqual(Exponential("0 0 1", "0 0 1"), objects[6]);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void HardEdgeAtTheEnds_IsABoundEqualToTheDomain()
    {
        // Hard stop at 0: bound 0 (an empty first sub-domain); hard stop at 1: bound 1 (an empty last one).
        (int atStart, WrittenObjects startObjects) = Run(b => b.GetColorFunction(Stops((0f, s_red), (0f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied));
        (int atEnd, WrittenObjects endObjects) = Run(b => b.GetColorFunction(Stops((0f, s_red), (1f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Stitching("4 0 R 5 0 R", "0", 2), startObjects[atStart]);
        Assert.AreEqual(Exponential("1 0 0", "0 1 0"), startObjects[4]);
        Assert.AreEqual(Exponential("0 1 0", "0 0 1"), startObjects[5]);
        Assert.AreEqual(Stitching("4 0 R 5 0 R", "1", 2), endObjects[atEnd]);
        Assert.AreEqual(Exponential("1 0 0", "0 1 0"), endObjects[4]);
        Assert.AreEqual(Exponential("0 1 0", "0 0 1"), endObjects[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-113")]
    public void FirstStopAboveZero_IsPaddedToZero()
    {
        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0.25f, s_red), (1f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Stitching("4 0 R 5 0 R", "0.25", 2), objects[function]);
        Assert.AreEqual(Exponential("1 0 0", "1 0 0"), objects[4]);
        Assert.AreEqual(Exponential("1 0 0", "0 0 1"), objects[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-113")]
    public void LastStopBelowOne_IsPaddedToOne()
    {
        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0f, s_red), (0.75f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Stitching("4 0 R 5 0 R", "0.75", 2), objects[function]);
        Assert.AreEqual(Exponential("1 0 0", "0 0 1"), objects[4]);
        Assert.AreEqual(Exponential("0 0 1", "0 0 1"), objects[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-113")]
    public void BothEndsPadded_MakeThreeSegments()
    {
        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0.25f, s_red), (0.75f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Stitching("4 0 R 5 0 R 6 0 R", "0.25 0.75", 3), objects[function]);
        Assert.AreEqual(Exponential("1 0 0", "1 0 0"), objects[4]);
        Assert.AreEqual(Exponential("1 0 0", "0 0 1"), objects[5]);
        Assert.AreEqual(Exponential("0 0 1", "0 0 1"), objects[6]);
    }

    [TestMethod]
    [Requirement("FR-PDF-113")]
    public void SingleStop_IsAConstantFunctionWhateverItsOffset()
    {
        (int solid, WrittenObjects solidObjects) = Run(b => b.GetColorFunction(GradientStops.Solid(s_green), AlphaInterpolation.Premultiplied));
        (int offset, WrittenObjects offsetObjects) = Run(b => b.GetColorFunction(Stops((0.4f, s_green)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Exponential("0 1 0", "0 1 0"), solidObjects[solid]);
        Assert.AreEqual(Exponential("0 1 0", "0 1 0"), offsetObjects[offset]);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void Components_AreClampedAndRoundedToMillionths()
    {
        ColorF odd = new(1f / 3f, 1.5f, -0.5f, 1f);

        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0f, odd), (1f, new ColorF(0.1234567f, 0f, 1f, 1f))), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Exponential("0.333333 1 0", "0.123457 0 1"), objects[function]);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void Offsets_AreRoundedToMillionths()
    {
        // The float nearest 0.3 is 0.300000011920929, and the function data keeps six decimals.
        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0f, s_red), (0.3f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied));

        StringAssert.Contains(objects[function], "/Bounds[0.3]");
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void EqualGradients_ShareOneFunction()
    {
        // Two separate stop lists with equal values, asked for in turn, are one set of objects.
        (int[] numbers, WrittenObjects objects) = Run(b =>
        {
            int first = b.GetColorFunction(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied);
            int second = b.GetColorFunction(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), AlphaInterpolation.Straight);
            int third = b.GetColorFunction(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied);
            return new[] { first, second, third, b.FunctionCount };
        });

        Assert.AreEqual(3, numbers[0]);
        Assert.AreEqual(3, numbers[1]);
        Assert.AreEqual(3, numbers[2]);
        Assert.AreEqual(3, numbers[3]);
        Assert.AreEqual(3, objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void DifferentGradients_GetDifferentFunctions()
    {
        (int[] numbers, WrittenObjects objects) = Run(b => new[]
        {
            b.GetColorFunction(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied),
            b.GetColorFunction(Stops((0f, s_red), (0.6f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied),
        });

        // The second gradient has the same two segments (red to green, green to blue) at another bound: only its stitching function is new.
        Assert.AreEqual(3, numbers[0]);
        Assert.AreEqual(6, numbers[1]);
        Assert.AreEqual(4, objects.Count);
        StringAssert.Contains(objects[3], "/Bounds[0.5]");
        StringAssert.Contains(objects[6], "/Bounds[0.6]");
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void SegmentsInCommon_AreOneObject()
    {
        // The segment red to blue of the three-stop gradient is the whole of the two-stop gradient, which is therefore not written again.
        (int[] numbers, WrittenObjects objects) = Run(b => new[]
        {
            b.GetColorFunction(Stops((0f, s_red), (1f, s_blue), (1f, s_green)), AlphaInterpolation.Premultiplied),
            b.GetColorFunction(Stops((0f, s_red), (1f, s_blue)), AlphaInterpolation.Premultiplied),
            b.FunctionCount,
        });

        Assert.AreEqual(3, numbers[0]);
        Assert.AreEqual(4, numbers[1]);
        Assert.AreEqual(3, numbers[2]);
        Assert.AreEqual(3, objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void RepeatedSegmentsInOneFunction_AreOneObject()
    {
        // Three different segments are three objects; three segments that are all red to red are one object that the stitching function names three times.
        (int function, WrittenObjects objects) = Run(
            b => b.GetColorFunction(Stops((0f, s_red), (0.25f, s_red), (0.75f, s_blue), (1f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Stitching("4 0 R 5 0 R 6 0 R", "0.25 0.75", 3), objects[function]);
        Assert.AreEqual(4, objects.Count);

        (int second, WrittenObjects twice) = Run(
            b => b.GetColorFunction(Stops((0f, s_red), (0.25f, s_red), (0.75f, s_red), (1f, s_red)), AlphaInterpolation.Premultiplied));
        Assert.AreEqual(Stitching("4 0 R 4 0 R 4 0 R", "0.25 0.75", 3), twice[second]);
        Assert.AreEqual(2, twice.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void AlphaFunction_IsDeviceGrayWithTheSameOffsets()
    {
        GradientStops stops = Stops((0f, new ColorF(1f, 0f, 0f, 1f)), (0.5f, new ColorF(0f, 1f, 0f, 0.5f)), (1f, new ColorF(0f, 0f, 1f, 0f)));

        (StopFunctions functions, WrittenObjects objects) = Run(b => b.GetFunctions(stops, AlphaInterpolation.Straight));

        Assert.IsTrue(functions.HasAlpha);
        Assert.AreEqual(3, functions.Color);
        Assert.AreEqual(6, functions.Alpha);
        Assert.AreEqual(Stitching("4 0 R 5 0 R", "0.5", 2), objects[3]);
        Assert.AreEqual(Stitching("7 0 R 8 0 R", "0.5", 2), objects[6]);
        Assert.AreEqual(Exponential("1", "0.5"), objects[7]);
        Assert.AreEqual(Exponential("0.5", "0"), objects[8]);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void TwoAlphaStops_AreOneGrayFunction()
    {
        (int function, WrittenObjects objects) = Run(
            b => b.GetAlphaFunction(Stops((0f, new ColorF(1f, 0f, 0f, 0.25f)), (1f, new ColorF(1f, 0f, 0f, 1f)))));

        Assert.AreEqual(Exponential("0.25", "1"), objects[function]);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void OpaqueGradient_HasNoAlphaFunction()
    {
        (StopFunctions functions, WrittenObjects objects) = Run(b => b.GetFunctions(Stops((0f, s_red), (1f, s_blue)), AlphaInterpolation.Premultiplied));

        Assert.IsFalse(functions.HasAlpha);
        Assert.AreEqual(0, functions.Alpha);
        Assert.AreEqual(1, objects.Count);
        Assert.IsFalse(StopFunctionBuilder.HasAlpha(Stops((0f, s_red), (1f, s_blue))));
        Assert.IsTrue(StopFunctionBuilder.HasAlpha(Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, 0.9f)))));
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void AlphaPaddingFollowsTheColorPadding()
    {
        GradientStops stops = Stops((0.25f, new ColorF(1f, 0f, 0f, 0.5f)), (0.75f, new ColorF(0f, 0f, 1f, 1f)));

        (int function, WrittenObjects objects) = Run(b => b.GetAlphaFunction(stops));

        Assert.AreEqual(Stitching("4 0 R 5 0 R 6 0 R", "0.25 0.75", 3), objects[function]);
        Assert.AreEqual(Exponential("0.5", "0.5"), objects[4]);
        Assert.AreEqual(Exponential("0.5", "1"), objects[5]);
        Assert.AreEqual(Exponential("1", "1"), objects[6]);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void PremultipliedFadeFromTransparent_TakesTheColorOfTheVisibleEnd()
    {
        // Premultiplied, a fade from transparent black to opaque blue is blue everywhere; interpolated straight it would be darkened.
        GradientStops stops = Stops((0f, new ColorF(0f, 0f, 0f, 0f)), (1f, new ColorF(0f, 0f, 1f, 1f)));

        (int premultiplied, WrittenObjects objects) = Run(b => b.GetColorFunction(stops, AlphaInterpolation.Premultiplied));
        (int straight, WrittenObjects straightObjects) = Run(b => b.GetColorFunction(stops, AlphaInterpolation.Straight));

        Assert.AreEqual(Exponential("0 0 1", "0 0 1"), objects[premultiplied]);
        Assert.AreEqual(Exponential("0 0 0", "0 0 1"), straightObjects[straight]);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void PremultipliedFadeToTransparent_TakesTheColorOfTheVisibleEnd()
    {
        GradientStops stops = Stops((0f, new ColorF(1f, 0f, 0f, 0.5f)), (1f, new ColorF(0f, 1f, 0f, 0f)));

        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(stops, AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Exponential("1 0 0", "1 0 0"), objects[function]);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void PremultipliedWithPartialAlphas_InterpolatesTheColorsStraight()
    {
        GradientStops stops = Stops((0f, new ColorF(1f, 0f, 0f, 0.5f)), (1f, new ColorF(0f, 0f, 1f, 0.25f)));

        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(stops, AlphaInterpolation.Premultiplied));

        Assert.AreEqual(Exponential("1 0 0", "0 0 1"), objects[function]);
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void ColorFunctionEnds_AreReadFromTheStopsInOrder()
    {
        // A table over several two-stop gradients: the written C0 and C1 are the stop colors, independent of the other stops' alpha.
        (ColorF From, ColorF To, string C0, string C1)[] table =
        [
            (new ColorF(0f, 0f, 0f, 1f), new ColorF(1f, 1f, 1f, 1f), "0 0 0", "1 1 1"),
            (new ColorF(0.25f, 0.5f, 0.75f, 1f), new ColorF(0.75f, 0.5f, 0.25f, 1f), "0.25 0.5 0.75", "0.75 0.5 0.25"),
            (new ColorF(1f, 0f, 1f, 1f), new ColorF(0f, 1f, 0f, 1f), "1 0 1", "0 1 0"),
        ];

        foreach ((ColorF from, ColorF to, string c0, string c1) in table)
        {
            (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(Stops((0f, from), (1f, to)), AlphaInterpolation.Straight));
            (string actual0, string actual1) = EndsOf(objects[function]);
            Assert.AreEqual(c0, actual0);
            Assert.AreEqual(c1, actual1);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void ObjectNumbers_DependOnTheRequestsOnly()
    {
        (int[] first, WrittenObjects firstObjects) = Run(b => new[]
        {
            b.GetColorFunction(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied),
            b.GetColorFunction(Stops((0f, s_blue), (1f, s_red)), AlphaInterpolation.Premultiplied),
        });
        (int[] second, WrittenObjects secondObjects) = Run(b => new[]
        {
            b.GetColorFunction(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), AlphaInterpolation.Premultiplied),
            b.GetColorFunction(Stops((0f, s_blue), (1f, s_red)), AlphaInterpolation.Premultiplied),
        });

        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual(string.Join(',', firstObjects.Order), string.Join(',', secondObjects.Order));
        foreach (int number in firstObjects.Order)
        {
            Assert.AreEqual(firstObjects[number], secondObjects[number]);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void TooManySegments_AreRefused()
    {
        // 4,096 stops that all lie strictly inside (0, 1) are 4,097 segments once padded; 4,097 stops are 4,096 segments before any padding.
        var padded = new GradientStop[StopFunctionBuilder.MaxSegments + 1];
        for (int i = 0; i < padded.Length; i++)
        {
            padded[i] = new GradientStop((i + 1f) / (padded.Length + 1f), s_red);
        }

        var plain = new GradientStop[StopFunctionBuilder.MaxSegments + 2];
        for (int i = 0; i < plain.Length; i++)
        {
            plain[i] = new GradientStop((float)i / (plain.Length - 1), s_red);
        }

        var tooManyAfterPadding = GradientStops.Create(padded);
        var tooMany = GradientStops.Create(plain);

        _ = WrittenObjects.Capture(writer =>
        {
            StopFunctionBuilder builder = new(writer);
            _ = Assert.ThrowsExactly<ArgumentException>(() => builder.GetColorFunction(tooManyAfterPadding, AlphaInterpolation.Straight));
            _ = Assert.ThrowsExactly<ArgumentException>(() => builder.GetColorFunction(tooMany, AlphaInterpolation.Straight));
            _ = Assert.ThrowsExactly<ArgumentException>(() => builder.GetAlphaFunction(tooMany));
            Assert.AreEqual(0, builder.FunctionCount);
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void LargestGradient_IsWritten()
    {
        // 4,095 segments are 4,096 stops with the first at 0 and the last at 1; the arrays have 4,095 entries and 8,190 encode values.
        var stops = new GradientStop[StopFunctionBuilder.MaxSegments + 1];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = new GradientStop((float)i / (stops.Length - 1), i % 2 == 0 ? s_red : s_blue);
        }

        (int function, WrittenObjects objects) = Run(b => b.GetColorFunction(GradientStops.Create(stops), AlphaInterpolation.Straight));

        Assert.AreEqual(3, function);
        Assert.AreEqual(3, objects.Count);
        Assert.HasCount(StopFunctionBuilder.MaxSegments, WrittenObjects.ReferencesAfter(objects[3], "Functions"));
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void OpenObject_RefusesTheRequest()
    {
        _ = WrittenObjects.Capture(writer =>
        {
            StopFunctionBuilder builder = new(writer);
            int number = writer.AllocateObjectNumber();
            _ = writer.BeginObject(number);
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => builder.GetColorFunction(Stops((0f, s_red), (1f, s_blue)), AlphaInterpolation.Straight));
            writer.Values.WriteNull();
            writer.EndObject();
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-112")]
    public void Arguments_AreChecked()
    {
        _ = WrittenObjects.Capture(writer =>
        {
            StopFunctionBuilder builder = new(writer);
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => builder.GetColorFunction(null!, AlphaInterpolation.Straight));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => builder.GetAlphaFunction(null!));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.GetColorFunction(Stops((0f, s_red), (1f, s_blue)), (AlphaInterpolation)7));
        });
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new StopFunctionBuilder(null!));
    }
}
