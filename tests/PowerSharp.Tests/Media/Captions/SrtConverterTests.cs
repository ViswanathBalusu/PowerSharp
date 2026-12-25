// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Media;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media.Captions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-064")]
[Requirement("TR-MED-003")]
public sealed class SrtConverterTests
{
    private static string Convert(string srt, Encoding? encoding = null)
    {
        return Encoding.UTF8.GetString(SrtConverter.Convert((encoding ?? Encoding.UTF8).GetBytes(srt)));
    }

    [TestMethod]
    public void Convert_NumbersCommaPeriodAndMarkup()
    {
        string result = Convert("1\r\n00:00:01,500 --> 00:00:04,000 X1:10 X2:20\r\n<font color=\"red\"><i>Hi</i></font> {\\an8}you & <B>me</B>\r\n\r\nseven\r\n00:00:05.2 --> 00:00:06.25\r\na < b -> c\r\n\r\n00:01:00,000 --> 00:01:01,000\r\nlast\r\n\r\nstill the last\r\n");

        Assert.AreEqual(
            "WEBVTT\n\n1\n00:00:01.500 --> 00:00:04.000\n<i>Hi</i> you &amp; <b>me</b>\n\n00:00:05.200 --> 00:00:06.250\na &lt; b -&gt; c\n\n00:01:00.000 --> 00:01:01.000\nlast\nstill the last\n",
            result);
        Assert.IsTrue(WebVttDocument.Parse(Encoding.UTF8.GetBytes(result)).IsValid);
    }

    [TestMethod]
    public void Convert_Windows1252AndUtf16_AreDecoded()
    {
        const string Srt = "1\n00:00:00,000 --> 00:00:01,000\ncaf\u00E9\n";

        Assert.Contains("caf\u00E9", Convert(Srt, Encoding.Latin1));
        Assert.Contains("caf\u00E9", Encoding.UTF8.GetString(SrtConverter.Convert([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Srt)])));
    }

    [TestMethod]
    [DataRow("", "Line 1")]
    [DataRow("hello\n", "Line 1")]
    [DataRow("1\n00:00:00,000 --> nonsense\nx\n", "Line 2")]
    [DataRow("1\n00:00:02,000 --> 00:00:01,000\nx\n", "Line 2")]
    public void Convert_Damaged_ThrowsWithTheLine(string srt, string line)
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => Convert(srt));

        Assert.StartsWith(line, error.Message);
    }

    [TestMethod]
    public void Convert_ManyOpenings_StaysLinear()
    {
        string line = new('<', 200_000);
        string result = Convert("1\n00:00:00,000 --> 00:00:01,000\n" + line + "{\\" + line + "\n");

        Assert.Contains("&lt;&lt;", result);
    }
}
