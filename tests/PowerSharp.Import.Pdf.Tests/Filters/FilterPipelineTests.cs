// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="FilterPipeline"/> (T31.04.01): the order of a chain, its parameters, the abbreviations, unknown filters and the limits.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-060")]
[Requirement("FR-IMP-071")]
[Requirement("FR-IMP-073")]
public sealed class FilterPipelineTests
{
    private static byte[] Hex(ReadOnlySpan<byte> data)
    {
        return Encoding.ASCII.GetBytes(Convert.ToHexString(data) + ">");
    }

    [TestMethod]
    public void Decode_WithoutFilter_ReturnsTheData()
    {
        byte[] data = [1, 2, 3];
        PdfDecodedData result = new FilterTestContext().Decode("<< /Length 3 >>", data);

        CollectionAssert.AreEqual(data, result.Data.ToArray());
        Assert.AreEqual(PdfDecodeStatus.Complete, result.Status);
    }

    [TestMethod]
    [DataRow("<< /Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor 2 /Columns 4 >>] >>")]
    [DataRow("<< /Filter [/AHx /Fl] /DecodeParms [null << /Predictor 2 /Columns 4 >>] >>")]
    public void Decode_Chain_AppliesFiltersInOrderWithTheirParameters(string dictionary)
    {
        // The row 1 2 3 4 as differences.
        byte[] encoded = Hex(FilterTestContext.Zlib([1, 1, 1, 1]));
        PdfDecodedData result = new FilterTestContext().Decode(dictionary, encoded);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, result.Data.ToArray());
    }

    [TestMethod]
    public void Decode_ParametersShorterThanTheChain_UseTheDefaults()
    {
        byte[] encoded = Hex(FilterTestContext.Zlib([1, 1, 1]));
        PdfDecodedData result = new FilterTestContext().Decode("<< /Filter [/AHx /Fl] /DecodeParms [null] >>", encoded);

        CollectionAssert.AreEqual(new byte[] { 1, 1, 1 }, result.Data.ToArray());
    }

    [TestMethod]
    [DataRow("/ASCIIHexDecode", "/AHx", "4142>")]
    [DataRow("/ASCII85Decode", "/A85", "9jqo^~>")]
    [DataRow("/RunLengthDecode", "/RL", "\u0001AB\u0080")]
    [DataRow("/LZWDecode", "/LZW", "\u0080\u000B\u0060\u0050\u0022\u000C\u000C\u0085\u0001")]
    public void Decode_AbbreviatedNames_ReadLikeTheFullNames(string full, string abbreviated, string encoded)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(encoded);
        string expected = FilterTestContext.Hex($"<< /Filter {full} >>", bytes);

        Assert.IsGreaterThan(0, expected.Length);
        Assert.AreEqual(expected, FilterTestContext.Hex($"<< /Filter {abbreviated} >>", bytes));
        Assert.AreEqual(expected, Convert.ToHexString(new FilterTestContext().Decode($"<< /F {abbreviated} >>", bytes, inline: true).Data.Span));
    }

    [TestMethod]
    public void Resolve_KnowsEveryNameOfTheStandard()
    {
        var names = new PdfNameTable();
        (string Name, PdfFilterKind Kind)[] expected =
        [
            ("Fl", PdfFilterKind.Flate), ("CCF", PdfFilterKind.CcittFax), ("DCT", PdfFilterKind.Dct), ("FlateDecode", PdfFilterKind.Flate),
            ("CCITTFaxDecode", PdfFilterKind.CcittFax), ("DCTDecode", PdfFilterKind.Dct), ("JPXDecode", PdfFilterKind.Jpx),
            ("JBIG2Decode", PdfFilterKind.Jbig2), ("Crypt", PdfFilterKind.Crypt), ("flatedecode", PdfFilterKind.Unknown),
        ];
        foreach ((string name, PdfFilterKind kind) in expected)
        {
            Assert.AreEqual(kind, FilterNames.Resolve(names.Intern(Encoding.ASCII.GetBytes(name))), name);
        }
    }

    [TestMethod]
    public void Decode_FileSpecificationOfAStream_IsNotAFilter()
    {
        byte[] data = [0x41];
        PdfDecodedData result = new FilterTestContext().Decode("<< /F /AHx >>", data);

        CollectionAssert.AreEqual(data, result.Data.ToArray());
    }

    [TestMethod]
    public void Decode_IndirectNamesAndParameters_AreResolved()
    {
        var context = new FilterTestContext();
        PdfDictionary parameters = context.Dictionary("<< /Predictor 2 /Columns 3 >>");
        PdfObject name = context.Dictionary("<< /N /FlateDecode >>").Get("N"u8)!;
        var pipeline = new FilterPipeline(context.Guard, null, value => value is PdfReference reference
            ? reference.ObjectNumber == 1 ? name : parameters
            : value ?? PdfNull.Instance);

        PdfDecodedData result = pipeline.Decode(context.Dictionary("<< /Filter 1 0 R /DecodeParms 2 0 R >>"), FilterTestContext.Zlib([1, 1, 1]));

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result.Data.ToArray());
    }

    [TestMethod]
    [DataRow("<< /Filter /Secret >>", "Secret")]
    [DataRow("<< /Filter [/AHx /Secret] >>", "Secret")]
    [DataRow("<< /Filter 5 >>", "Integer")]
    [DataRow("<< /Filter [/JPXDecode /AHx] >>", "JPXDecode")]
    [DataRow("<< /Filter [/AHx /Crypt] >>", "Crypt")]
    public void Decode_UnknownFilter_MakesTheStreamUnavailableAndNamesIt(string dictionary, string named)
    {
        var context = new FilterTestContext();
        PdfDecodedData result = context.Decode(dictionary, [0x41]);

        Assert.AreEqual(PdfDecodeStatus.Unavailable, result.Status);
        Assert.IsTrue(result.Data.IsEmpty);
        Assert.AreEqual(1, context.Count("PS3105"));
        _ = context.Aggregator.Complete();
        Diagnostic diagnostic = context.Sink.Diagnostics.Single();
        Assert.Contains(named, diagnostic.Message);
    }

    [TestMethod]
    [DataRow("<< /Filter /Crypt >>", "3431")]
    [DataRow("<< /Filter [/Crypt /AHx] /DecodeParms [<< /Name /Identity >> null] >>", "41")]
    public void Decode_CryptAtTheStart_IsAppliedByTheObjectStore(string dictionary, string expected)
    {
        Assert.AreEqual(expected, FilterTestContext.Hex(dictionary, dictionary.Contains("AHx", StringComparison.Ordinal) ? "41>"u8.ToArray() : "41"u8.ToArray()));
    }

    [TestMethod]
    public void Decode_LongUnknownName_IsCutInTheMessage()
    {
        var context = new FilterTestContext();
        _ = context.Decode($"<< /Filter /{new string('x', 5000)}#0A >>", []);
        _ = context.Aggregator.Complete();

        Assert.IsLessThan(200, context.Sink.Diagnostics.Single().Message.Length);
    }

    [TestMethod]
    public void Decode_ChainLongerThanTheMaximum_IsUnavailable()
    {
        static string Chain(int count)
        {
            return $"<< /Filter [{string.Join(' ', Enumerable.Repeat("/RL", count))}] >>";
        }

        var context = new FilterTestContext();

        Assert.AreEqual(PdfDecodeStatus.Complete, context.Decode(Chain(FilterPipeline.MaxFilters), [128]).Status);
        Assert.AreEqual(PdfDecodeStatus.Unavailable, context.Decode(Chain(FilterPipeline.MaxFilters + 1), [128]).Status);
        Assert.AreEqual(1, context.Count("PS3105"));
    }

    [TestMethod]
    public void DecodeImageData_StopsInFrontOfTheImageFilter()
    {
        var context = new FilterTestContext();
        PdfDecodedData result = context.Pipeline.DecodeImageData(
            context.Dictionary("<< /Filter [/AHx /JPXDecode] /DecodeParms [null << /X 1 >>] >>"), Hex([9, 8, 7]));

        CollectionAssert.AreEqual(new byte[] { 9, 8, 7 }, result.Data.ToArray());
        Assert.AreEqual(PdfFilterKind.Jpx, result.ImageFilter);
        Assert.AreEqual(1L, result.ImageParameters!.Get("X"u8)!.AsInteger());
        Assert.AreEqual(0, context.Count("PS3105"));

        Assert.IsNull(context.Pipeline.DecodeSamples(result, PdfDictionary.Empty));
        Assert.AreEqual(1, context.Count("PS3106"));
    }

    // ------------------------------------------------------------------ limits (section 8.2)

    [TestMethod]
    public void Decode_RatioBomb_IsCutAtTheRatio()
    {
        var limits = new PdfImportLimits { MaxDecompressionRatio = 100 };
        var context = new FilterTestContext(limits);
        byte[] encoded = FilterTestContext.Zlib(new byte[20_000_000]);
        PdfDecodedData result = context.Decode("<< /Filter /FlateDecode >>", encoded);

        Assert.AreEqual(Math.Max(1024 * 1024, encoded.Length * 100), result.Data.Length);
        Assert.AreEqual(PdfDecodeStatus.Partial, result.Status);
        Assert.AreEqual(1, context.Count("PS3119"));
        Assert.AreEqual(0, context.Count("PS3106"));
    }

    [TestMethod]
    public void Decode_RatioBelowTheThreshold_IsNotChecked()
    {
        var context = new FilterTestContext(new PdfImportLimits { MaxDecompressionRatio = 1 });
        PdfDecodedData result = context.Decode("<< /Filter /FlateDecode >>", FilterTestContext.Zlib(new byte[1024 * 1024]));

        Assert.AreEqual(1024 * 1024, result.Data.Length);
        Assert.AreEqual(PdfDecodeStatus.Complete, result.Status);
    }

    [TestMethod]
    public void Decode_ChainOfBombs_IsMeasuredAgainstTheEncodedData()
    {
        // Two levels of compression would multiply the ratio if each filter were measured on its own.
        var context = new FilterTestContext();
        byte[] encoded = FilterTestContext.Zlib(FilterTestContext.Zlib(new byte[30_000_000]));
        PdfDecodedData result = context.Decode("<< /Filter [/Fl /Fl] >>", encoded);

        Assert.AreEqual(Math.Max(1024 * 1024, encoded.Length * 1000), result.Data.Length);
        Assert.AreEqual(1, context.Count("PS3119"));
    }

    [TestMethod]
    [DataRow("/ASCIIHexDecode", "41414141414141414141>")]
    [DataRow("/ASCII85Decode", "zzz~>")]
    [DataRow("/RunLengthDecode", "\u00F6A\u0080")]
    [DataRow("/LZWDecode", "\u0080\u000B\u0060\u0050\u0022\u000C\u000C\u0085\u0001")]
    public void Decode_StreamLimit_CutsTheOutputOfEveryFilter(string filter, string encoded)
    {
        var context = new FilterTestContext(new PdfImportLimits { MaxStreamDecodedBytes = 7 });
        PdfDecodedData result = context.Decode($"<< /Filter {filter} >>", Encoding.Latin1.GetBytes(encoded));

        Assert.AreEqual(7, result.Data.Length);
        Assert.AreEqual(PdfDecodeStatus.Partial, result.Status);
        Assert.AreEqual(1, context.Count("PS3119"));
    }

    [TestMethod]
    public void Decode_ExactlyTheStreamLimit_IsComplete()
    {
        var context = new FilterTestContext(new PdfImportLimits { MaxStreamDecodedBytes = 7 });
        PdfDecodedData result = context.Decode("<< /Filter /AHx >>", "41414141414141>"u8.ToArray());

        Assert.AreEqual(7, result.Data.Length);
        Assert.AreEqual(PdfDecodeStatus.Complete, result.Status);
    }

    [TestMethod]
    public void Decode_TotalLimit_ThrowsOverSeveralStreams()
    {
        var context = new FilterTestContext(new PdfImportLimits { MaxTotalDecodedBytes = 5 });
        _ = context.Decode("<< /Filter /AHx >>", "414141>"u8.ToArray());

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => context.Decode("<< /Filter /AHx >>", "414141>"u8.ToArray()));
        Assert.Contains("MaxTotalDecodedBytes", exception.Message);
    }

    [TestMethod]
    public void Decode_IntermediateOutput_CountsTowardsTheTotal()
    {
        var context = new FilterTestContext();
        _ = context.Decode("<< /Filter [/AHx /RL] >>", Hex([0xFF, 0x41, 0x80]));

        // Three bytes of the first filter and two of the second.
        Assert.AreEqual(5L, context.Guard.GetCharged(context.Limits[PdfLimitKind.MaxTotalDecodedBytes]));
    }
}
