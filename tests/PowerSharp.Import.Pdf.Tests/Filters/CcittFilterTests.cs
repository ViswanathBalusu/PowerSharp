// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>
/// Tests of <see cref="CcittFilter"/> (T31.04.06). The data is put together from the code tables of ITU-T T.4 and T.6: a white row of 8 pixels, and a
/// row of 3 white, 2 black and 3 white pixels.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-066")]
public sealed class CcittFilterTests
{
    // T.4 table 2: white 8 = 10011, white 3 = 1000, black 2 = 11. T.6: V0 = 1, horizontal mode = 001. EOL = 11 zeros and a one.
    private const string Eol = "000000000001";
    private const string WhiteRow = "10011";
    private const string MixedRow = "1000 11 1000";
    private const string MixedRowTwoDimensional = "001 1000 11 1";

    private static string Decode(string parameters, string bits, bool damaged = false)
    {
        return FilterTestContext.Hex($"<< /Filter /CCITTFaxDecode /DecodeParms << /Columns 8 {parameters} >> >>", FilterTestContext.Bits(bits), damaged);
    }

    [TestMethod]
    public void Group4_NegativeK()
    {
        Assert.AreEqual("FFE7", Decode("/K -1", "1" + MixedRowTwoDimensional + Eol + Eol));
        Assert.AreEqual("0018", Decode("/K -7 /BlackIs1 true", "1" + MixedRowTwoDimensional + Eol + Eol));
        Assert.AreEqual("FFE7", Decode("/K -1 /Rows 2 /EndOfBlock false", "1" + MixedRowTwoDimensional));
    }

    [TestMethod]
    public void Group3OneDimensional_ZeroK()
    {
        Assert.AreEqual("FFE7", Decode("/Rows 2 /EndOfBlock false", WhiteRow + MixedRow));
        Assert.AreEqual("FFE7", Decode("/K 0 /EndOfLine true /Rows 2", Eol + WhiteRow + Eol + MixedRow));
        Assert.AreEqual("FFE7", Decode("/K 0 /EncodedByteAlign true /Rows 2 /EndOfBlock false", WhiteRow + "000" + MixedRow));
    }

    [TestMethod]
    public void Group3TwoDimensional_PositiveK()
    {
        // The bit behind an EOL tells whether the row is coded in one dimension.
        Assert.AreEqual("FFE7", Decode("/K 4 /EndOfLine true /Rows 2", Eol + "1" + WhiteRow + Eol + "0" + MixedRowTwoDimensional));
    }

    [TestMethod]
    public void ReadParameters_MapsEveryEntry()
    {
        var context = new FilterTestContext();
        PdfDictionary dictionary = context.Dictionary(
            "<< /K 3 /Columns 100 /Rows 50 /EncodedByteAlign true /EndOfLine true /EndOfBlock false /BlackIs1 true /DamagedRowsBeforeError 2 >>");
        CcittFaxParameters actual = CcittFilter.ReadParameters(dictionary, static value => value ?? PdfNull.Instance, out bool valid);

        Assert.IsTrue(valid);
        Assert.AreEqual(new CcittFaxParameters(1, 100, 50, true, true, false, true, 2), actual);
        Assert.AreEqual(new CcittFaxParameters(), CcittFilter.ReadParameters(null, static value => value ?? PdfNull.Instance, out valid));
        Assert.IsTrue(valid);
    }

    [TestMethod]
    public void ReadParameters_OutOfRange_UsesTheDefaultAndReports()
    {
        var context = new FilterTestContext();
        CcittFaxParameters actual = CcittFilter.ReadParameters(
            context.Dictionary("<< /Columns 0 /Rows -4 >>"), static value => value ?? PdfNull.Instance, out bool valid);

        Assert.IsFalse(valid);
        Assert.AreEqual(1728, actual.Columns);
        Assert.AreEqual(0, actual.Rows);
    }

    [TestMethod]
    public void Decode_DamagedData_KeepsTheRowsBeforeIt()
    {
        Assert.AreEqual("FF", Decode("/K -1 /Rows 2", "1 0000000 00000000 00000000 11111111", damaged: true));
        Assert.AreEqual(string.Empty, Decode("/K -1", string.Empty, damaged: true));
    }

    [TestMethod]
    public void DecodeSamples_GivesTheSizeOfTheImage()
    {
        var context = new FilterTestContext();
        PdfDecodedData data = context.Pipeline.DecodeImageData(
            context.Dictionary("<< /Filter /CCF /DecodeParms << /K -1 /Columns 8 >> >>"), FilterTestContext.Bits("1" + MixedRowTwoDimensional + Eol + Eol));
        PdfImageSamples? samples = context.Pipeline.DecodeSamples(data, PdfDictionary.Empty);

        Assert.AreEqual(PdfFilterKind.CcittFax, data.ImageFilter);
        Assert.IsNotNull(samples);
        Assert.AreEqual((8, 2, 1, 1), (samples.Width, samples.Height, samples.Components, samples.BitsPerComponent));
    }

    [TestMethod]
    public void Decode_MoreRowsThanThePixelLimit_DropsThem()
    {
        // 64 white rows of 8 pixels; the limit allows 5.
        var context = new FilterTestContext(new PdfImportLimits { MaxImagePixels = 40 });
        PdfDecodedData result = context.Decode("<< /Filter /CCF /DecodeParms << /K -1 /Columns 8 >> >>", Convert.FromHexString("FFFFFFFFFFFFFFFF"));

        Assert.AreEqual("FFFFFFFFFF", Convert.ToHexString(result.Data.Span));
        Assert.AreEqual(1, context.Count("PS3119"));

        PdfDecodedData wide = context.Decode("<< /Filter /CCF /DecodeParms << /K -1 /Columns 2000000000 >> >>", [0xFF]);
        Assert.IsTrue(wide.Data.IsEmpty);
        Assert.AreEqual(2, context.Count("PS3119"));
    }
}
