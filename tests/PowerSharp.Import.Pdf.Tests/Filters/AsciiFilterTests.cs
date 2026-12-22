// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="AsciiHexFilter"/> and <see cref="Ascii85Filter"/> (T31.04.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-064")]
public sealed class AsciiFilterTests
{
    [TestMethod]
    [DataRow("4142>", "4142")]
    [DataRow(" 4 1\r\n42\t>4344", "4142")]
    [DataRow("aBcD>", "ABCD")]
    [DataRow("417>", "4170")]
    [DataRow("4142", "4142")]
    [DataRow(">", "")]
    public void AsciiHex_Decodes(string encoded, string expected)
    {
        Assert.AreEqual(expected, FilterTestContext.Hex("<< /Filter /ASCIIHexDecode >>", Encoding.Latin1.GetBytes(encoded)));
    }

    [TestMethod]
    public void AsciiHex_OtherCharacters_AreSkipped()
    {
        Assert.AreEqual("4142", FilterTestContext.Hex("<< /Filter /ASCIIHexDecode >>", "4x1:42G>"u8.ToArray(), damaged: true));
    }

    [TestMethod]
    [DataRow("9jqo^~>", "4D616E20")]
    [DataRow("9 j\r\nq\to^ ~>zz", "4D616E20")]
    [DataRow("z9jqo^z~>", "000000004D616E2000000000")]
    [DataRow("s8W-!~>", "FFFFFFFF")]
    [DataRow("9jqo^", "4D616E20")]
    [DataRow("~>", "")]
    public void Ascii85_Decodes(string encoded, string expected)
    {
        Assert.AreEqual(expected, FilterTestContext.Hex("<< /Filter /ASCII85Decode >>", Encoding.Latin1.GetBytes(encoded)));
    }

    [TestMethod]
    [DataRow("4D")]
    [DataRow("4D61")]
    [DataRow("4D616E")]
    [DataRow("FF")]
    [DataRow("FFFF")]
    [DataRow("00")]
    [DataRow("0000FF")]
    public void Ascii85_FinalPartialGroup_GivesOneByteLessThanItsCharacters(string data)
    {
        // Section 7.4.3: pad with zero bytes, take the five digits, keep one more than there are bytes.
        byte[] bytes = Convert.FromHexString(data);
        byte[] padded = new byte[4];
        bytes.CopyTo(padded, 0);
        var value = new BigInteger(padded, isUnsigned: true, isBigEndian: true);
        char[] digits = new char[5];
        for (int i = 4; i >= 0; i--)
        {
            digits[i] = (char)('!' + (int)(value % 85));
            value /= 85;
        }

        string encoded = new string(digits, 0, bytes.Length + 1) + "~>";
        Assert.AreEqual(data, FilterTestContext.Hex("<< /Filter /ASCII85Decode >>", Encoding.Latin1.GetBytes(encoded)));
    }

    [TestMethod]
    [DataRow("9jq{o^~>", "4D616E20")]
    [DataRow("9jzqo^~>", "4D616E20")]
    [DataRow("9jqo^9~>", "4D616E20")]
    public void Ascii85_Errors_AreSkippedAndReported(string encoded, string expected)
    {
        Assert.AreEqual(expected, FilterTestContext.Hex("<< /Filter /ASCII85Decode >>", Encoding.Latin1.GetBytes(encoded), damaged: true));
    }

    [TestMethod]
    public void Ascii85_GroupAbove32Bits_IsReported()
    {
        // The next digit after FFFFFFFF, modulo 2 to the power of 32.
        Assert.AreEqual("00000000", FilterTestContext.Hex("<< /Filter /ASCII85Decode >>", "s8W-\"~>"u8.ToArray(), damaged: true));
    }
}
