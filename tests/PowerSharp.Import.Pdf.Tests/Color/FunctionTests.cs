// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Color;

/// <summary>Tests of the functions of types 0, 2 and 3 (T31.08.04). The expected values are worked out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-147")]
public sealed class FunctionTests
{
    // Reads object 3 of a document as a function.
    private static PdfFunction? Read(string text, byte[]? data = null, int recovered = 0, PdfImportLimits? limits = null, params string[] more)
    {
        (string, byte[]?)[] rest = Array.ConvertAll(more, static item => (item, (byte[]?)null));
        using var document = PdfTestDocument.Open(
            limits, [("<< /Type /Catalog /Pages 2 0 R >>", null), ("<< /Type /Pages /Kids [] >>", null), (text, data), .. rest]);
        PdfFunction? function = new FunctionReader(document.Store, document.Document.Streams).Read(new PdfReference(3, 0));
        Assert.AreEqual(recovered, document.Count("PS3104"));
        return function;
    }

    private static string Evaluate(PdfFunction? function, params double[] inputs)
    {
        Assert.IsNotNull(function);
        double[] outputs = new double[function.OutputCount];
        function.Evaluate(inputs, outputs);
        return string.Join(' ', outputs.Select(static value => Math.Round(value, 6).ToString(CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    [DataRow(0.0, "1 0")]
    [DataRow(0.5, "0.75 0.25")]
    [DataRow(1.0, "0 1")]
    [DataRow(-3.0, "1 0")]
    [DataRow(7.0, "0 1")]
    [DataRow(double.NaN, "1 0")]
    public void Exponential_InterpolatesBetweenTheEnds(double input, string expected)
    {
        PdfFunction? function = Read("<< /FunctionType 2 /Domain [0 1] /C0 [1 0] /C1 [0 1] /N 2 >>");
        Assert.AreEqual(expected, Evaluate(function, input));
    }

    [TestMethod]
    public void Exponential_HasDefaultsAndARange()
    {
        Assert.AreEqual("0.3", Evaluate(Read("<< /FunctionType 2 /Domain [0 1] /N 1 >>"), 0.3));
        Assert.AreEqual("0.2", Evaluate(Read("<< /FunctionType 2 /Domain [0 1] /Range [0.1 0.2] /N 1 >>"), 0.3));
        Assert.AreEqual("0.1", Evaluate(Read("<< /FunctionType 2 /Domain [0 1] /Range [0.1 0.2] /N 1 >>"), 0));
        Assert.AreEqual("0", Evaluate(Read("<< /FunctionType 2 /Domain [0 1] /N -1 >>"), 0), "An infinite result.");
        Assert.AreEqual("4", Evaluate(Read("<< /FunctionType 2 /Domain [1 2] /N 2 >>"), 2));
    }

    [TestMethod]
    [DataRow(1, "A0", "1 0 1 0")]
    [DataRow(2, "1B", "0 1 2 3")]
    [DataRow(4, "0F5A", "0 15 5 10")]
    [DataRow(8, "00FF0180", "0 255 1 128")]
    [DataRow(12, "001FFF800123", "1 4095 2048 291")]
    [DataRow(16, "0000FFFF01008000", "0 65535 256 32768")]
    [DataRow(24, "000000FFFFFF010000800000", "0 16777215 65536 8388608")]
    [DataRow(32, "00000000FFFFFFFF0100000080000000", "0 4294967295 16777216 2147483648")]
    public void Samples_OfEveryDepthAreRead(int bits, string data, string expected)
    {
        double max = Math.Pow(2, bits) - 1;
        string text = string.Create(CultureInfo.InvariantCulture, $"<< /FunctionType 0 /Domain [0 3] /Range [0 {max}] /Size [4] /BitsPerSample {bits} >>");
        PdfFunction? function = Read(text, Convert.FromHexString(data));
        Assert.AreEqual(expected, string.Join(' ', Enumerable.Range(0, 4).Select(index => Evaluate(function, index))));
    }

    [TestMethod]
    public void Samples_AreInterpolatedInOneDimension()
    {
        // Two outputs: 0, 255 and 255, 0. Decode turns the second into -1 to 1.
        PdfFunction? function = Read("<< /FunctionType 0 /Domain [-1 1] /Range [0 1 -1 1] /Size 2 /BitsPerSample 8 >>", [0, 255, 255, 0]);
        Assert.AreEqual("0 1", Evaluate(function, -1));
        Assert.AreEqual("0.25 0.5", Evaluate(function, -0.5));
        Assert.AreEqual("1 -1", Evaluate(function, 1));
        Assert.AreEqual("1 -1", Evaluate(function, 5));

        // Encode reversed, Decode beyond the range.
        function = Read("<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 8 /Encode [1 0] /Decode [0 2] >>", [0, 255]);
        Assert.AreEqual("1", Evaluate(function, 0));
        Assert.AreEqual("0.5", Evaluate(function, 0.75));
        Assert.AreEqual("0", Evaluate(function, 1));

        // Encode beyond the table.
        function = Read("<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 8 /Encode [-1 9] >>", [0, 255]);
        Assert.AreEqual("0", Evaluate(function, 0));
        Assert.AreEqual("0.5", Evaluate(function, 0.15));
        Assert.AreEqual("1", Evaluate(function, 1));
    }

    [TestMethod]
    public void Samples_AreInterpolatedInTwoDimensions()
    {
        // The first input varies fastest: f(0,0) = 0, f(1,0) = 10, f(2,0) = 20, f(0,1) = 100, f(1,1) = 110, f(2,1) = 220.
        PdfFunction? function = Read("<< /FunctionType 0 /Domain [0 2 0 1] /Range [0 255] /Size [3 2] /BitsPerSample 8 >>", [0, 10, 20, 100, 110, 220]);
        Assert.AreEqual("20", Evaluate(function, 2, 0));
        Assert.AreEqual("100", Evaluate(function, 0, 1));
        Assert.AreEqual("55", Evaluate(function, 0.5, 0.5));
        Assert.AreEqual("165", Evaluate(function, 1.5, 1));
        Assert.AreEqual("90", Evaluate(function, 1.5, 0.5), "The mean of 10, 20, 110 and 220.");
    }

    [TestMethod]
    public void MissingSamples_AreZero()
    {
        PdfFunction? function = Read("<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 16 >>", [255, 255, 128], recovered: 1);
        Assert.AreEqual("1", Evaluate(function, 0));
        Assert.AreEqual("0.500008", Evaluate(function, 1), "0x8000 of 0xFFFF.");
    }

    [TestMethod]
    [DataRow("/Size [5 5]", "/Range [0.25 1]")]
    [DataRow("/Size [9999999999 2]", "/Range [0.25 1]")]
    public void TablesOverTheLimit_GiveTheMinimum(string size, string range)
    {
        PdfFunction? function = Read(
            $"<< /FunctionType 0 /Domain [0 1 0 1] {range} {size} /BitsPerSample 8 >>", [255], recovered: 1, new PdfImportLimits { MaxFunctionSamples = 24 });
        Assert.AreEqual("0.25", Evaluate(function, 1, 1));
    }

    [TestMethod]
    public void TooManyCorners_GiveTheMinimum()
    {
        string domain = string.Concat(Enumerable.Repeat("0 1 ", 10));
        string size = string.Concat(Enumerable.Repeat("2 ", 10));
        string text = $"<< /FunctionType 0 /Domain [{domain}] /Range [0 1] /Size [{size}] /BitsPerSample 8 >>";
        double[] inputs = Enumerable.Repeat(0.5, 10).ToArray();
        byte[] data = Enumerable.Repeat((byte)255, 1024).ToArray();

        Assert.AreEqual("1", Evaluate(Read(text, data), inputs));
        Assert.AreEqual("0", Evaluate(Read(text, data, recovered: 1, new PdfImportLimits { MaxType4Operations = 1023 }), inputs));
    }

    [TestMethod]
    [DataRow(0.0, "0")]
    [DataRow(0.25, "0.5")]
    [DataRow(0.4999999, "1")]
    [DataRow(0.5, "10")]
    [DataRow(0.75, "5")]
    [DataRow(1.0, "0")]
    public void Stitching_ChoosesThePart(double input, string expected)
    {
        PdfFunction? function = Read(
            "<< /FunctionType 3 /Domain [0 1] /Functions [4 0 R 5 0 R] /Bounds [0.5] /Encode [0 1 1 0] >>",
            null, 0, null, "<< /FunctionType 2 /Domain [0 1] /N 1 >>", "<< /FunctionType 2 /Domain [0 1] /C1 [10] /N 1 >>");
        Assert.AreEqual(expected, Evaluate(function, input));
    }

    [TestMethod]
    public void Stitching_HandlesEmptyParts()
    {
        const string Constant = "<< /FunctionType 2 /Domain [0 1] /C0 [{0}] /C1 [{0}] /N 1 >>";
        string[] parts = [Constant.Replace("{0}", "1", StringComparison.Ordinal), Constant.Replace("{0}", "2", StringComparison.Ordinal), Constant.Replace("{0}", "3", StringComparison.Ordinal)];
        PdfFunction? function = Read("<< /FunctionType 3 /Domain [0 1] /Functions [4 0 R 5 0 R 6 0 R] /Bounds [0 0] /Encode [0 1 0 1 0 1] >>", null, 0, null, parts);
        Assert.AreEqual("3", Evaluate(function, 0));

        function = Read("<< /FunctionType 3 /Domain [0 1] /Functions [4 0 R] /Bounds [] /Encode [0 1] >>", null, 0, null, parts);
        Assert.AreEqual("1", Evaluate(function, 1));
    }

    [TestMethod]
    [DataRow("<< /FunctionType 2 /N 1 >>")]
    [DataRow("<< /FunctionType 2 /Domain [1 0] /N 1 >>")]
    [DataRow("<< /FunctionType 2 /Domain [0] /N 1 >>")]
    [DataRow("<< /FunctionType 2 /Domain [0 /x] /N 1 >>")]
    [DataRow("<< /FunctionType 2 /Domain [0 1] >>")]
    [DataRow("<< /FunctionType 2 /Domain [0 1] /N 1 /C0 [0 1] >>")]
    [DataRow("<< /FunctionType 2 /Domain [0 1 0 1] /N 1 >>")]
    [DataRow("<< /FunctionType 2 /Domain [0 1] /N 1 /Range [0 1 0 1] >>")]
    [DataRow("<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 8 >>")]
    [DataRow("<< /FunctionType 1 /Domain [0 1] >>")]
    [DataRow("<< /FunctionType 3 /Domain [0 1] /Functions [3 0 R] /Bounds [] /Encode [0 1] >>")]
    [DataRow("<< /FunctionType 3 /Domain [0 1] /Functions [] /Bounds [] /Encode [] >>")]
    [DataRow("<< /FunctionType 3 /Domain [0 1] /Functions [4 0 R 4 0 R] /Bounds [] /Encode [0 1 0 1] >>")]
    [DataRow("<< /FunctionType 3 /Domain [0 1] /Functions [4 0 R 4 0 R 4 0 R] /Bounds [0.5 0.4] /Encode [0 1 0 1 0 1] >>")]
    [DataRow("<< /FunctionType 3 /Domain [0 1] /Functions [4 0 R 4 0 R] /Bounds [0.5] /Encode [0 1] >>")]
    [DataRow("/Identity")]
    public void InvalidFunctions_AreNone(string text)
    {
        Assert.IsNull(Read(text, null, 0, null, "<< /FunctionType 2 /Domain [0 1] /N 1 >>"));
    }

    [TestMethod]
    [DataRow("/Size [2] /BitsPerSample 3")]
    [DataRow("/Size [2]")]
    [DataRow("/Size [2 2] /BitsPerSample 8")]
    [DataRow("/Size [0] /BitsPerSample 8")]
    [DataRow("/BitsPerSample 8")]
    public void InvalidSampledFunctions_AreNone(string entries)
    {
        Assert.IsNull(Read($"<< /FunctionType 0 /Domain [0 1] /Range [0 1] {entries} >>", Encoding.ASCII.GetBytes("ab")));
    }

    [TestMethod]
    public void WrongCounts_AreAnArgumentError()
    {
        PdfFunction? function = Read("<< /FunctionType 2 /Domain [0 1] /N 1 >>");
        _ = Assert.ThrowsExactly<ArgumentException>(() => function!.Evaluate([1, 2], new double[1]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => function!.Evaluate([1], new double[2]));
    }
}
