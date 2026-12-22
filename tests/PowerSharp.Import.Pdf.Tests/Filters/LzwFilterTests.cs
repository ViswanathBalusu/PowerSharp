// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="LzwFilter"/> (T31.04.03): the example of the standard, both values of EarlyChange, the full table and damaged data.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-062")]
public sealed class LzwFilterTests
{
    private const string Lzw = "<< /Filter /LZWDecode >>";
    private const string LateLzw = "<< /Filter /LZWDecode /DecodeParms << /EarlyChange 0 >> >>";

    [TestMethod]
    public void Decode_ExampleOfTheStandard_GivesItsData()
    {
        // ISO 32000-2 section 7.4.4.2: the codes 256 45 258 258 65 259 66 257 of 9 bits.
        byte[] encoded = Convert.FromHexString("800B6050220C0C8501");

        Assert.AreEqual("2D2D2D2D2D412D2D2D42", FilterTestContext.Hex(Lzw, encoded));
    }

    [TestMethod]
    [DataRow(true, 300)]
    [DataRow(true, 60_000)]
    [DataRow(false, 300)]
    [DataRow(false, 60_000)]
    public void Decode_EveryCodeLength_GivesTheData(bool early, int length)
    {
        byte[] data = FilterTestContext.Sample(length);

        Assert.AreEqual(Convert.ToHexString(data), FilterTestContext.Hex(early ? Lzw : LateLzw, Encode(data, early, clearWhenFull: true)));
    }

    [TestMethod]
    public void Decode_WrongEarlyChange_DoesNotGiveTheData()
    {
        byte[] data = FilterTestContext.Sample(5_000);
        var context = new FilterTestContext();

        Assert.AreNotEqual(Convert.ToHexString(data), Convert.ToHexString(context.Decode(Lzw, Encode(data, early: false, clearWhenFull: true)).Data.Span));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Decode_FullTableWithoutClear_KeepsTheTable(bool early)
    {
        byte[] data = FilterTestContext.Sample(60_000);

        Assert.AreEqual(Convert.ToHexString(data), FilterTestContext.Hex(early ? Lzw : LateLzw, Encode(data, early, clearWhenFull: false)));
    }

    [TestMethod]
    public void Decode_WithoutLeadingClear_Works()
    {
        Assert.AreEqual("41", FilterTestContext.Hex(Lzw, Codes(65, 257)));
    }

    [TestMethod]
    public void Decode_CodeOutsideTheTable_KeepsTheDataBeforeIt()
    {
        Assert.AreEqual("4142", FilterTestContext.Hex(Lzw, Codes(256, 65, 66, 400, 67, 257), damaged: true));

        // The first code after a clear cannot be the one being defined.
        Assert.AreEqual(string.Empty, FilterTestContext.Hex(Lzw, Codes(256, 258, 257), damaged: true));
    }

    [TestMethod]
    public void Decode_WithoutEndOfData_IsReported()
    {
        Assert.AreEqual("4142", FilterTestContext.Hex(Lzw, Codes(256, 65, 66), damaged: true));
        Assert.AreEqual(string.Empty, FilterTestContext.Hex(Lzw, []));
    }

    private static byte[] Codes(params int[] codes)
    {
        var bits = new StringBuilder();
        foreach (int code in codes)
        {
            _ = bits.Append(code.ToString("b9", CultureInfo.InvariantCulture));
        }

        return FilterTestContext.Bits(bits.ToString());
    }

    // An encoder that keeps its table as strings, written from the description in the standard.
    private static byte[] Encode(byte[] data, bool early, bool clearWhenFull)
    {
        var bits = new StringBuilder();
        Dictionary<string, int> table = [];
        int width = 9;
        int next = 0;
        void Emit(int code)
        {
            _ = bits.Append(code.ToString("b" + width.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
        }

        void Clear()
        {
            table.Clear();
            for (int i = 0; i < 256; i++)
            {
                table[((char)i).ToString()] = i;
            }

            next = 258;
        }

        Clear();
        Emit(256);
        string current = string.Empty;
        foreach (byte value in data)
        {
            string longer = current + (char)value;
            if (table.ContainsKey(longer))
            {
                current = longer;
                continue;
            }

            Emit(table[current]);
            if (next < 4096)
            {
                table[longer] = next++;

                // The decoder adds each entry one code later than the encoder.
                int known = next - 1;
                width = (known + (early ? 1 : 0)) switch { < 512 => 9, < 1024 => 10, < 2048 => 11, _ => 12 };
            }

            if (clearWhenFull && next == 4094)
            {
                Emit(256);
                Clear();
                width = 9;
            }

            current = ((char)value).ToString();
        }

        if (current.Length > 0)
        {
            Emit(table[current]);
            if (next < 4096)
            {
                next++;
                width = (next - 1 + (early ? 1 : 0)) switch { < 512 => 9, < 1024 => 10, < 2048 => 11, _ => 12 };
            }
        }

        Emit(257);
        return FilterTestContext.Bits(bits.ToString());
    }
}
