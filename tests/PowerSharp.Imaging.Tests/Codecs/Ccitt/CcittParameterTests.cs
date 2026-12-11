// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// Tests of <see cref="CcittFax.Decode"/> and <see cref="Bitonal"/> (T14.21.04, FR-IMG-348, FR-IMG-349, FR-IMG-352): the parameter
/// checks, the layouts that the parameters select, damaged rows repaired from the previous row and counted with PS1402, both polarities
/// of <see cref="Bitonal.CopyRows"/>, the pixel and dimension limits and cancellation. The streams are made by the test encoder from the
/// T.4 tables; the expected pixels are written out as strings and packed by the helper below, not by the codec.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-348")]
[Requirement("FR-IMG-349")]
[Requirement("FR-IMG-352")]
[Requirement("TR-IMG-025")]
public sealed class CcittParameterTests
{
    private const int Columns = 40;

    private static readonly DiagnosticCode s_corrupt = DiagnosticCode.Parse("PS1402");

    private static readonly DiagnosticCode s_unsupported = DiagnosticCode.Parse("PS1404");

    private static readonly DiagnosticCode s_limitReached = DiagnosticCode.Parse("PS1416");

    private static readonly string[] s_good =
    [
        P("w40"),
        P("w5b10w25"),
        P("b40"),
        P("w20b20"),
        P("w1b1w38"),
    ];

    // A row that is wider than the 40 columns: the white run after the black one runs past the end of the row.
    private static readonly string s_wide = P("w5b10w30");

    private static readonly CcittTestEncoder.Layout s_eol = new(Eol: true, Rtc: 6);

    // ------------------------------------------------------------------ polarity and the Bitonal type

    [TestMethod]
    public void Decode_StoresBlackAs1_AndCopyRowsWritesBothPolarities()
    {
        // white 2 "0111", black 3 "10", white 2 "0111", black 1 "010": ..###..# in 13 bits, then zero padding.
        byte[] data = [0x79, 0xD0];

        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: 8));

        Assert.AreEqual(8, image.Width);
        Assert.AreEqual(1, image.Height);
        Assert.AreEqual(1, image.Stride);
        Assert.AreEqual(0, image.DamagedRows);
        CollectionAssert.AreEqual(new byte[] { 0b0011_1001 }, image.Rows.ToArray());

        byte[] blackIs1 = new byte[1];
        byte[] blackIs0 = new byte[1];
        image.CopyRows(blackIs1, blackIs1: true);
        image.CopyRows(blackIs0, blackIs1: false);

        CollectionAssert.AreEqual(new byte[] { 0b0011_1001 }, blackIs1);
        CollectionAssert.AreEqual(new byte[] { 0b1100_0110 }, blackIs0);
    }

    [TestMethod]
    public void CopyRows_LeavesThePaddingBitsZeroInBothPolarities_AndTheBytesBeyondTheImageAlone()
    {
        // Ten columns: two bytes per row, the last six bits of the second byte are padding.
        string[] rows = [P("b1w8b1"), P("w10"), P("b10")];
        var image = new Bitonal(10, 3, PackRows(rows));

        byte[] destination = new byte[3 * 2 + 4];
        Array.Fill(destination, (byte)0xAA);
        image.CopyRows(destination, blackIs1: false);

        // Pixels 1 = black: 10000000 01000000 | 00000000 00000000 | 11111111 11000000. Inverted and the padding cleared:
        byte[] expected = [0x7F, 0x80, 0xFF, 0xC0, 0x00, 0x00, 0xAA, 0xAA, 0xAA, 0xAA];
        CollectionAssert.AreEqual(expected, destination);

        Array.Fill(destination, (byte)0xAA);
        image.CopyRows(destination, blackIs1: true);
        expected = [0x80, 0x40, 0x00, 0x00, 0xFF, 0xC0, 0xAA, 0xAA, 0xAA, 0xAA];
        CollectionAssert.AreEqual(expected, destination);
    }

    [TestMethod]
    public void CopyRows_WideImage_InvertsEveryPixel()
    {
        // 203 columns: 26 bytes per row (3 padding bits), long enough for the vector path and its tail.
        int width = 203;
        string[] rows = new string[7];
        for (int y = 0; y < rows.Length; y++)
        {
            StringBuilder row = new();
            for (int x = 0; x < width; x++)
            {
                row.Append(((x * 7) + (y * 13)) % 5 < 2 ? '#' : '.');
            }

            rows[y] = row.ToString();
        }

        var image = new Bitonal(width, rows.Length, PackRows(rows));
        byte[] inverted = new byte[image.Stride * image.Height];
        image.CopyRows(inverted, blackIs1: false);

        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < image.Stride * 8; x++)
            {
                int bit = (inverted[(y * image.Stride) + (x >> 3)] >> (7 - (x & 7))) & 1;
                int expected = x >= width ? 0 : rows[y][x] == '#' ? 0 : 1;
                Assert.AreEqual(expected, bit, string.Create(CultureInfo.InvariantCulture, $"pixel {x},{y}"));
            }
        }
    }

    [TestMethod]
    public void CopyRows_ADestinationThatIsTooShort_Throws()
    {
        var image = new Bitonal(10, 3, new byte[6]);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => image.CopyRows(new byte[5], blackIs1: true));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => image.CopyRows(new byte[5], blackIs1: false));
    }

    [TestMethod]
    public void BitonalConstructor_CopiesTheRows_ClearsThePaddingBits_AndChecksTheSizes()
    {
        byte[] source = [0xFF, 0xFF, 0x12, 0xFF];
        var image = new Bitonal(9, 2, source);
        source[0] = 0;

        // Nine columns: two bytes per row; the seven bits after the ninth pixel are cleared.
        CollectionAssert.AreEqual(new byte[] { 0xFF, 0x80, 0x12, 0x80 }, image.Rows.ToArray());
        Assert.AreEqual(2, image.Stride);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitonal(0, 1, new byte[1]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitonal(8, 0, ReadOnlySpan<byte>.Empty));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitonal(9, 2, new byte[3]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitonal(9, 2, new byte[5]));
    }

    // ------------------------------------------------------------------ the parameters select the layout

    private sealed record Layouts(string Name, CcittTestEncoder.Layout Layout, CcittFaxParameters Parameters, bool Lsb = false);

    private static readonly Layouts[] s_layouts =
    [
        new("mh", new(), new(Columns: Columns)),
        new("mh-eol-rtc", s_eol, new(Columns: Columns)),
        new("mh-eol-required", s_eol, new(Columns: Columns, EndOfLine: true)),
        new("mh-aligned", new(AlignRows: true), new(Columns: Columns, EncodedByteAlign: true)),
        new("mh-tiff2-lsb", new(AlignRows: true), new(Columns: Columns, ByteAlignedRowsWithoutEol: true, LeastSignificantBitFirst: true), Lsb: true),
        new("mr-k4", new(Eol: true, Rtc: 6, K: 4), new(K: 4, Columns: Columns, EndOfLine: true)),
        new("mr-k2-aligned", new(Eol: true, PadAfterEol: true, Rtc: 6, K: 2), new(K: 2, Columns: Columns, EncodedByteAlign: true, EndOfLine: true)),
        new("mmr", new(Group4: true, Rtc: 2), new(K: -1, Columns: Columns)),
        new("mmr-aligned", new(Group4: true, AlignRows: true, Rtc: 2), new(K: -1, Columns: Columns, EncodedByteAlign: true)),
        new("mmr-lsb", new(Group4: true, Rtc: 2), new(K: -1, Columns: Columns, LeastSignificantBitFirst: true), Lsb: true),
    ];

    [TestMethod]
    public void Decode_EveryLayout_ReturnsTheRows_WithoutDiagnostics()
    {
        foreach (Layouts layout in s_layouts)
        {
            CollectingDiagnosticsSink sink = new();
            byte[] data = Stream(s_good, layout.Layout, layout.Lsb);

            Bitonal image = CcittFax.Decode(data, layout.Parameters, default, new DecodeOptions { Diagnostics = sink });

            AssertImage(s_good, image, layout.Name);
            Assert.AreEqual(0, image.DamagedRows, layout.Name);
            Assert.AreEqual(0, sink.Count, layout.Name + ": diagnostics " + Describe(sink));
        }
    }

    [TestMethod]
    public void Decode_RowsBelowTheDataRows_ReadsExactlyThatManyRows_AndTheBlockFlagIsOptional()
    {
        // Three rows of an EOL stream without RTC, with EndOfBlock false: exactly Rows rows, then the rest is not looked at.
        byte[] data = Stream(s_good, new(Eol: true), lsb: false);

        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, Rows: 3, EndOfBlock: false));

        AssertImage(s_good.Take(3).ToArray(), image, "rows 3");
    }

    [TestMethod]
    public void Decode_RowsAboveTheDataRows_ReturnsTheRowsThatThereAre_WithPS1402()
    {
        CollectingDiagnosticsSink sink = new();
        byte[] data = Stream(s_good.Take(2).ToArray(), s_eol, lsb: false);

        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, Rows: 5), default, new DecodeOptions { Diagnostics = sink });

        AssertImage(s_good.Take(2).ToArray(), image, "short");
        Assert.AreEqual(1, Count(sink, s_corrupt), Describe(sink));
        Assert.AreEqual(0, image.DamagedRows);
    }

    [TestMethod]
    public void Decode_NoRowsAtAll_ThrowsImageDecodeExceptionWithPS1402()
    {
        CollectingDiagnosticsSink sink = new();

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => CcittFax.Decode([], new CcittFaxParameters(Columns: Columns), default, new DecodeOptions { Diagnostics = sink }));

        Assert.AreEqual(s_corrupt, exception.Code);
        Assert.AreEqual(1, Count(sink, s_corrupt), Describe(sink));

        // Only an RTC: the block ends before the first row.
        byte[] rtcOnly = CcittTestBits.Pack(string.Concat(Enumerable.Repeat(CcittTestEncoder.Eol, 6)));
        exception = Assert.ThrowsExactly<ImageDecodeException>(() => CcittFax.Decode(rtcOnly, new CcittFaxParameters(Columns: Columns)));
        Assert.AreEqual(s_corrupt, exception.Code);
    }

    // ------------------------------------------------------------------ damaged rows

    private static string[] WithBad(params int[] badRows)
    {
        string[] rows = [.. s_good];
        foreach (int index in badRows)
        {
            rows[index] = s_wide;
        }

        return rows;
    }

    [TestMethod]
    public void DamagedRow_WithEols_IsRepairedFromThePreviousRow_AndCounted()
    {
        CollectingDiagnosticsSink sink = new();
        byte[] data = Stream(WithBad(2), s_eol, lsb: false);

        Bitonal image = CcittFax.Decode(
            data,
            new CcittFaxParameters(Columns: Columns, EndOfLine: true, DamagedRowsBeforeError: 1),
            default,
            new DecodeOptions { Diagnostics = sink });

        // Row 2 is a copy of row 1; the decoder moved to the next EOL and went on.
        AssertImage([s_good[0], s_good[1], s_good[1], s_good[3], s_good[4]], image, "repaired");
        Assert.AreEqual(1, image.DamagedRows);
        Assert.AreEqual(1, Count(sink, s_corrupt), Describe(sink));
    }

    [TestMethod]
    public void DamagedRow_WithTheDefaultTolerance_EndsTheDecodeWithTheRowsSoFar()
    {
        CollectingDiagnosticsSink sink = new();
        byte[] data = Stream(WithBad(2), s_eol, lsb: false);

        Bitonal image = CcittFax.Decode(
            data,
            new CcittFaxParameters(Columns: Columns, EndOfLine: true),
            default,
            new DecodeOptions { Diagnostics = sink });

        AssertImage([s_good[0], s_good[1]], image, "stopped");
        Assert.AreEqual(0, image.DamagedRows);
        Assert.AreEqual(1, Count(sink, s_corrupt), Describe(sink));
    }

    [TestMethod]
    public void DamagedRows_BeyondTheTolerance_EndAfterTheTolerance()
    {
        // Rows 1 and 3 are damaged. One is tolerated: row 1 is repaired, row 3 ends the decode.
        byte[] data = Stream(WithBad(1, 3), s_eol, lsb: false);
        var one = new CcittFaxParameters(Columns: Columns, EndOfLine: true, DamagedRowsBeforeError: 1);

        Bitonal image = CcittFax.Decode(data, one);

        AssertImage([s_good[0], s_good[0], s_good[2]], image, "one tolerated");
        Assert.AreEqual(1, image.DamagedRows);

        // Two are tolerated: both are repaired and every row is returned.
        image = CcittFax.Decode(data, one with { DamagedRowsBeforeError = 2 });

        AssertImage([s_good[0], s_good[0], s_good[2], s_good[2], s_good[4]], image, "two tolerated");
        Assert.AreEqual(2, image.DamagedRows);

        // More than there are: the same.
        image = CcittFax.Decode(data, one with { DamagedRowsBeforeError = 1000 });

        Assert.AreEqual(5, image.Height);
        Assert.AreEqual(2, image.DamagedRows);
    }

    [TestMethod]
    public void DamagedFirstRow_IsFilledWithWhite_WhenTolerated_AndFailsWhenNot()
    {
        byte[] data = Stream(WithBad(0), s_eol, lsb: false);

        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, EndOfLine: true, DamagedRowsBeforeError: 1));

        AssertImage([P("w40"), s_good[1], s_good[2], s_good[3], s_good[4]], image, "white first row");
        Assert.AreEqual(1, image.DamagedRows);

        CollectingDiagnosticsSink sink = new();
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, EndOfLine: true), default, new DecodeOptions { Diagnostics = sink }));

        Assert.AreEqual(s_corrupt, exception.Code);
        Assert.AreEqual(1, Count(sink, s_corrupt), Describe(sink));
    }

    [TestMethod]
    public void DamagedRow_WithoutEols_CannotResynchronize_SoTheRowsAfterItAreLost()
    {
        byte[] data = Stream(WithBad(2), new CcittTestEncoder.Layout(), lsb: false);

        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, DamagedRowsBeforeError: 3));

        AssertImage([s_good[0], s_good[1], s_good[1]], image, "no EOL");
        Assert.AreEqual(1, image.DamagedRows);
    }

    [TestMethod]
    public void DamagedRow_InGroup4_RepairsOneRow_AndDropsTheRest()
    {
        // Row 0 is white (V0 against the white line). Row 1 starts with VR3: a1 would lie three pixels past the end of the row.
        byte[] data = CcittTestBits.Pack("1" + "0000011" + "1" + "000000000001000000000001");
        CollectingDiagnosticsSink sink = new();
        var parameters = new CcittFaxParameters(K: -1, Columns: Columns, DamagedRowsBeforeError: 1);

        Bitonal image = CcittFax.Decode(data, parameters, default, new DecodeOptions { Diagnostics = sink });

        AssertImage([P("w40"), P("w40")], image, "g4");
        Assert.AreEqual(1, image.DamagedRows);
        Assert.AreEqual(1, Count(sink, s_corrupt), Describe(sink));

        image = CcittFax.Decode(data, parameters with { DamagedRowsBeforeError = 0 });

        AssertImage([P("w40")], image, "g4 strict");
    }

    [TestMethod]
    public void DamagedRow_InGroup3TwoDimensional_ResynchronizesAtTheNextEol()
    {
        // K = 2: row 0 is one-dimensional, row 1 two-dimensional against row 0 and row 2 one-dimensional and damaged.
        string[] rows = [s_good[0], s_good[1], s_wide];
        byte[] data = Stream(rows, new(Eol: true, Rtc: 6, K: 2), lsb: false);
        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(K: 2, Columns: Columns, EndOfLine: true, DamagedRowsBeforeError: 1));

        AssertImage([s_good[0], s_good[1], s_good[1]], image, "mr");
        Assert.AreEqual(1, image.DamagedRows);
    }

    [TestMethod]
    public void DataThatEndsInsideARow_CountsAsADamagedRow()
    {
        CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(s_good, new CcittTestEncoder.Layout(Eol: true));

        // The data stops after the EOL of row 4 and the white run of one pixel (000111) that starts it; the padding zeros cannot finish a black code.
        byte[] data = CcittTestBits.Pack(encoded.Bits[..(encoded.RowEnds[3] + 12 + 6)]);

        // Row 4 is cut after its first codes: tolerated, it is a copy of row 3; not tolerated, it is not there.
        Bitonal tolerated = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, EndOfLine: true, DamagedRowsBeforeError: 1));
        Bitonal strict = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, EndOfLine: true));

        AssertImage([s_good[0], s_good[1], s_good[2], s_good[3], s_good[3]], tolerated, "tolerated");
        Assert.AreEqual(1, tolerated.DamagedRows);
        AssertImage(s_good.Take(4).ToArray(), strict, "strict");
    }

    [TestMethod]
    public void UncompressedModeExtension_ReturnsTheRowsBefore_WithPS1404()
    {
        CollectingDiagnosticsSink sink = new();

        // Row 0 is white, row 1 starts with the uncompressed-mode entry.
        byte[] data = CcittTestBits.Pack("1" + "0000001111" + "0101010101" + "000000000001000000000001");
        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(K: -1, Columns: Columns), default, new DecodeOptions { Diagnostics = sink });

        AssertImage([P("w40")], image, "extension");
        Assert.AreEqual(1, Count(sink, s_unsupported), Describe(sink));
        Assert.AreEqual(0, Count(sink, s_corrupt), Describe(sink));

        // In the first row there is nothing to return.
        byte[] first = CcittTestBits.Pack("0000001111" + "0101010101");
        CollectingDiagnosticsSink firstSink = new();
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => CcittFax.Decode(first, new CcittFaxParameters(K: -1, Columns: Columns), default, new DecodeOptions { Diagnostics = firstSink }));

        Assert.AreEqual(s_unsupported, exception.Code);
        Assert.AreEqual(1, Count(firstSink, s_unsupported), Describe(firstSink));
    }

    // ------------------------------------------------------------------ parameters and limits

    [TestMethod]
    public void Columns_OutsideOneToTheDimensionLimit_AreRejected()
    {
        byte[] data = Stream(s_good, s_eol, lsb: false);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: -5)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: 32_769)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: int.MaxValue)));

        // The limit of the options counts, whatever its action is.
        foreach (LimitAction action in new[] { LimitAction.Clamp, LimitAction.Fail })
        {
            var options = new DecodeOptions { Limits = new ImageLimits { MaxDimension = 100, Action = action } };
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: 101), default, options));
        }
    }

    [TestMethod]
    public void Columns_AtTheDimensionLimit_Decode()
    {
        // One white row of 32,768 pixels: runs of 2,560 (make-up codes) and the rest.
        string row = new('.', 32_768);
        byte[] data = Stream([row], new CcittTestEncoder.Layout(), lsb: false);

        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: 32_768));

        Assert.AreEqual(32_768, image.Width);
        Assert.AreEqual(4096, image.Stride);
        Assert.AreEqual(1, image.Height);
        Assert.IsTrue(image.Rows.ToArray().All(static b => b == 0));
    }

    [TestMethod]
    public void NegativeRowsOrTolerance_AndNullParameters_AreRejected()
    {
        byte[] data = Stream(s_good, s_eol, lsb: false);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, Rows: -1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, DamagedRowsBeforeError: -1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => CcittFax.Decode(data, null!));
    }

    [TestMethod]
    public void RowsWithoutALimit_StopAtThePixelLimit_AndReportPS1416()
    {
        CollectingDiagnosticsSink sink = new();
        byte[] data = Stream(s_good, s_eol, lsb: false);

        // Room for three rows of 40 pixels.
        var options = new DecodeOptions { Diagnostics = sink, Limits = new ImageLimits { MaxPixels = 3 * Columns } };
        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns), default, options);

        AssertImage(s_good.Take(3).ToArray(), image, "pixel limit");
        Assert.AreEqual(1, Count(sink, s_limitReached), Describe(sink));
    }

    [TestMethod]
    public void RowsWithoutALimit_UnderTheFailAction_RefuseAtThePixelLimit()
    {
        CollectingDiagnosticsSink sink = new();
        byte[] data = Stream(s_good, s_eol, lsb: false);
        var options = new DecodeOptions { Diagnostics = sink, Limits = new ImageLimits { MaxPixels = 3 * Columns, Action = LimitAction.Fail } };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns), default, options));

        Assert.AreEqual(1, Count(sink, s_limitReached), Describe(sink));
        Assert.AreEqual(1, Count(sink, DiagnosticCode.Parse("PS0511")), Describe(sink));
    }

    [TestMethod]
    public void RowsAbovePixelLimit_AreClamped_OrRefusedBeforeTheDataIsRead()
    {
        byte[] data = Stream(s_good, s_eol, lsb: false);
        var parameters = new CcittFaxParameters(Columns: Columns, Rows: 5);
        var clamp = new DecodeOptions { Limits = new ImageLimits { MaxPixels = 3 * Columns } };

        AssertImage(s_good.Take(3).ToArray(), CcittFax.Decode(data, parameters, default, clamp), "clamped");

        // The refusal does not depend on the data: even a stream without a row is refused for the size that the parameters state.
        CollectingDiagnosticsSink sink = new();
        var fail = new DecodeOptions { Diagnostics = sink, Limits = new ImageLimits { MaxPixels = 3 * Columns, Action = LimitAction.Fail } };
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => CcittFax.Decode([], parameters, default, fail));
        Assert.AreEqual(1, Count(sink, s_limitReached), Describe(sink));
    }

    [TestMethod]
    public void RowsAbovePixelLimit_WithShorterData_ReturnsTheRowsThatThereAre()
    {
        CollectingDiagnosticsSink sink = new();
        byte[] data = Stream(s_good.Take(2).ToArray(), s_eol, lsb: false);
        var options = new DecodeOptions { Diagnostics = sink, Limits = new ImageLimits { MaxPixels = 3 * Columns } };

        Bitonal image = CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns, Rows: 5), default, options);

        AssertImage(s_good.Take(2).ToArray(), image, "short");
        Assert.AreEqual(0, Count(sink, s_limitReached), Describe(sink));
        Assert.AreEqual(1, Count(sink, s_corrupt), Describe(sink));
    }

    [TestMethod]
    public void AColumnCountAbovePixelLimit_IsRefused()
    {
        byte[] data = Stream(s_good, s_eol, lsb: false);
        var options = new DecodeOptions { Limits = new ImageLimits { MaxPixels = Columns - 1 } };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => CcittFax.Decode(data, new CcittFaxParameters(Columns: Columns), default, options));
    }

    // ------------------------------------------------------------------ cancellation

    [TestMethod]
    public void Decode_ACancelledToken_Throws()
    {
        // 200 rows of a white Group 4 row (one V0 bit each), 16 columns.
        byte[] data = CcittTestBits.Pack(new string('1', 200) + "000000000001000000000001");
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => CcittFax.Decode(data, new CcittFaxParameters(K: -1, Columns: 16), source.Token));
    }

    private sealed class CancellingSink(CancellationTokenSource source) : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            source.Cancel();
            return DiagnosticAction.Continue;
        }
    }

    [TestMethod]
    public void Decode_CancelledWhileDecoding_StopsAtTheNextCheck()
    {
        // Every one of 300 rows is damaged and tolerated, each reports PS1402 (the first one cancels the token); the rows are cheap, so
        // the check after at most 64 rows ends the decode long before the 300 rows are done.
        string[] rows = Enumerable.Repeat(s_wide, 300).ToArray();
        byte[] data = Stream(rows, s_eol, lsb: false);
        using var source = new CancellationTokenSource();
        var options = new DecodeOptions { Diagnostics = new CancellingSink(source) };
        var parameters = new CcittFaxParameters(Columns: Columns, EndOfLine: true, DamagedRowsBeforeError: 1000);

        Assert.ThrowsExactly<OperationCanceledException>(() => CcittFax.Decode(data, parameters, source.Token, options));
    }

    // ------------------------------------------------------------------ helpers

    private static byte[] Stream(string[] rows, CcittTestEncoder.Layout layout, bool lsb)
    {
        return CcittTestBits.Pack(CcittTestEncoder.Encode(rows, layout).Bits, lsb);
    }

    private static int Count(CollectingDiagnosticsSink sink, DiagnosticCode code)
    {
        return sink.Diagnostics.Where(d => d.Code == code).Sum(static d => d.Occurrences);
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.ToString() + " x" + d.Occurrences.ToString(CultureInfo.InvariantCulture)));
    }

    // Expands "w10b5w85" into ten white, five black and 85 white pixels.
    private static string P(string spec)
    {
        StringBuilder pixels = new();
        int index = 0;
        while (index < spec.Length)
        {
            char colour = spec[index] == 'b' ? '#' : '.';
            index++;
            int start = index;
            while (index < spec.Length && char.IsAsciiDigit(spec[index]))
            {
                index++;
            }

            pixels.Append(colour, int.Parse(spec.AsSpan(start, index - start), NumberStyles.None, CultureInfo.InvariantCulture));
        }

        return pixels.ToString();
    }

    // Packs rows of '#' and '.' into bytes, 1 = black, most significant bit first, padding bits zero.
    private static byte[] PackRows(string[] rows)
    {
        int width = rows[0].Length;
        int stride = (width + 7) / 8;
        byte[] bytes = new byte[stride * rows.Length];
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (rows[y][x] == '#')
                {
                    bytes[(y * stride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                }
            }
        }

        return bytes;
    }

    private static void AssertImage(string[] expected, Bitonal actual, string name)
    {
        Assert.AreEqual(Columns, actual.Width, name + ": width");
        Assert.AreEqual(expected.Length, actual.Height, name + ": height");
        Assert.AreEqual(5, actual.Stride, name + ": stride");
        CollectionAssert.AreEqual(PackRows(expected), actual.Rows.ToArray(), name + ": pixels");
    }
}
