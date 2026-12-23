// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Images;

/// <summary>Tests of <see cref="InlineImageParser"/> (T31.09.02): the keys, the lengths that are known, and the search for the end.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-161")]
public sealed class InlineImageTests
{
    private readonly PdfOpenContext _context = new();

    // Reads an image after BI; the result is its data and what follows it.
    private (string? Data, string Following, string Dictionary) Read(string content)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(content);
        InlineImage? image = InlineImageParser.Read(bytes, 0, _context.Names, _context.Guard, _context.Limits, out int end);
        return (
            image is null ? null : content.Substring(image.Offset, image.Length),
            content[end..],
            image is null ? string.Empty : PdfOpenContext.Text(image.Dictionary));
    }

    [TestMethod]
    public void AbbreviatedKeys_AreWrittenOut()
    {
        (string? data, string rest, string dictionary) = Read("/W 2 /H 1 /BPC 8 /CS /G /D [1 0] /DP null /IM false /I true /Other 5 ID ab EI Q");

        Assert.AreEqual("ab", data);
        Assert.AreEqual(" Q", rest);
        Assert.AreEqual(
            "<</Width 2 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray /Decode [1 0] /ImageMask false /Interpolate true /Other 5>>", dictionary);

        Assert.AreEqual("<</ColorSpace [/Indexed /DeviceRGB 1 <000000FFFFFF>]>>", Read("/CS [/I /RGB 1 <000000FFFFFF>] ID a EI").Dictionary);
        Assert.AreEqual("<</ColorSpace /DeviceCMYK /Filter [/AHx /Fl]>>", Read("/CS /CMYK /F [/AHx /Fl] ID a> EI").Dictionary);
        Assert.AreEqual("<</ColorSpace /Named>>", Read("/CS /Named ID a EI").Dictionary);
    }

    [TestMethod]
    [DataRow("/W 9 /H 1 /BPC 8 /CS /G ID ab EI q cd EI Q", "ab EI q c", null)]
    [DataRow("/W 9 /H 1 /BPC 8 /CS /G ID ab EI q c EI Q", "ab EI q c", " Q")]
    [DataRow("/W 3 /H 1 /BPC 8 /CS /RGB ID ab EI q c EI Q", "ab EI q c", " Q")]
    [DataRow("/W 9 /H 9 /IM true ID ab EI q cab EI q c EI Q", "ab EI q cab EI q c", " Q")]
    [DataRow("/L 9 /F /Fl ID ab EI q cEI Q", "ab EI q c", " Q")]
    [DataRow("/F /AHx ID 61 EI q 62> EI Q", "61 EI q 62>", " Q")]
    [DataRow("/F [/A85 /Fl] ID 9jq EI Q o^~>EI Q", "9jq EI Q o^~>", " Q")]
    [DataRow("/F /RL ID \u0007 EI q ab\u0080 EI Q", "\u0007 EI q ab\u0080", " Q")]
    public void KnownLengths_AreUsed(string content, string data, string? rest)
    {
        // The first has a length that no EI follows, so that the end is searched.
        (string? actual, string following, _) = Read(content);
        Assert.AreEqual(rest is null ? "ab" : data, actual);
        Assert.AreEqual(rest ?? " q cd EI Q", following);
        Assert.AreEqual(0, _context.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("a EI\u0001 b EI Q", "a EI\u0001 b", " Q")]
    [DataRow("aEI b EI\nQ", "aEI b", "\nQ")]
    [DataRow("a EIx b EI\nq 1 0 0 1 0 0 cm", "a EIx b", "\nq 1 0 0 1 0 0 cm")]
    [DataRow("a EI zz b EI 1 0 0 1 0 0 cm", "a EI zz b", " 1 0 0 1 0 0 cm")]
    [DataRow("a EI", "a", "")]
    [DataRow("a EI (text) Tj", "a", " (text) Tj")]
    [DataRow("a EI/P Do", "a", "/P Do")]
    [DataRow("EI Q", "", " Q")]
    public void TheEnd_IsSearched(string content, string data, string rest)
    {
        (string? actual, string following, _) = Read("/F /DCT ID " + content);
        Assert.AreEqual(data, actual);
        Assert.AreEqual(rest, following);
        Assert.AreEqual(0, _context.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("/F /DCT ID a b c", "a b c", "")]
    [DataRow("/F /DCT ID a EI zz", "a", " zz")]
    [DataRow("/W 1 q", null, "q")]
    [DataRow("/W 1", null, "")]
    [DataRow("/W ID a EI Q", "a", " Q")]
    [DataRow("5 /F /DCT ID a EI Q", "a", " Q")]
    public void Damage_IsTolerated(string content, string? data, string rest)
    {
        (string? actual, string following, _) = Read(content);
        Assert.AreEqual(data, actual);
        Assert.AreEqual(rest, following);
        Assert.AreEqual(1, _context.Count("PS3104"));
    }

    [TestMethod]
    public void SampleBytes_CountsWholeRows()
    {
        Dictionary<string, long?> cases = new()
        {
            ["/Width 9 /Height 2 /BitsPerComponent 1 /ColorSpace /DeviceGray"] = 4,
            ["/Width 3 /Height 2 /BitsPerComponent 4 /ColorSpace /DeviceRGB"] = 10,
            ["/Width 2 /Height 2 /ColorSpace /DeviceCMYK"] = 16,
            ["/Width 2147483647 /Height 2147483647 /BitsPerComponent 16 /ColorSpace /DeviceCMYK"] = null,
            ["/Width 2 /Height 2 /ColorSpace /Name"] = null,
            ["/Width 2 /Height -2 /ColorSpace /DeviceGray"] = null,
            ["/Width 2 /Height 2 /BitsPerComponent 3 /ColorSpace /DeviceGray"] = null,
            ["/Width 2"] = null,
        };
        foreach ((string entries, long? expected) in cases)
        {
            Assert.AreEqual(expected, InlineImageParser.SampleBytes(_context.Dictionary($"<< {entries} >>")), entries);
        }
    }
}
