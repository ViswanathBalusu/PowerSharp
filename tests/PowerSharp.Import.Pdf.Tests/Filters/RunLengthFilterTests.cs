// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="RunLengthFilter"/> (T31.04.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-065")]
public sealed class RunLengthFilterTests
{
    private const string RunLength = "<< /Filter /RunLengthDecode >>";

    [TestMethod]
    [DataRow("004180", "41")]
    [DataRow("0241424380", "414243")]
    [DataRow("FF4180", "4141")]
    [DataRow("FD41004280", "4141414142")]
    [DataRow("8000410041", "")]
    [DataRow("0041", "41")]
    [DataRow("", "")]
    public void Decode_Runs(string encoded, string expected)
    {
        Assert.AreEqual(expected, FilterTestContext.Hex(RunLength, Convert.FromHexString(encoded)));
    }

    [TestMethod]
    public void Decode_LongestRuns()
    {
        string literal = Convert.ToHexString(FilterTestContext.Sample(128));
        string repeated = new StringRepeat("5A", 128).ToString();

        Assert.AreEqual(literal + repeated, FilterTestContext.Hex(RunLength, Convert.FromHexString("7F" + literal + "815A80")));
    }

    [TestMethod]
    [DataRow("054142", "4142")]
    [DataRow("0041FE", "41")]
    public void Decode_CutRun_KeepsTheBytesItHas(string encoded, string expected)
    {
        Assert.AreEqual(expected, FilterTestContext.Hex(RunLength, Convert.FromHexString(encoded), damaged: true));
    }

    private readonly record struct StringRepeat(string Text, int Count)
    {
        public override string ToString()
        {
            return string.Concat(System.Linq.Enumerable.Repeat(Text, Count));
        }
    }
}
