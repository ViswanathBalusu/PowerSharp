// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Numbers in caches and literals (T16.07.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-043")]
[Requirement("SR-CHM-046")]
[Requirement("FR-CHM-061")]
[Requirement("FR-CHM-062")]
[Requirement("FR-CHM-063")]
[Requirement("FR-CHM-064")]
public sealed class NumberCacheReadTests
{
    [TestMethod]
    [DataRow("1.1000000000000001", 1.1)]
    [DataRow(" -1.5E3 ", -1500.0)]
    [DataRow("+0.5", 0.5)]
    [DataRow("46000", 46000.0)]
    public void Numbers_AreInvariant(string text, double expected)
    {
        (ChartValues values, string codes) = Read("<c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>" + text + "</c:v></c:pt>");
        Assert.AreEqual((new ChartValue(ChartValueKind.Number, expected, null, null), string.Empty), (values[0], codes));
    }

    [TestMethod]
    [DataRow("#N/A")]
    [DataRow("#DIV/0!")]
    [DataRow("#VALUE!")]
    [DataRow("#REF!")]
    [DataRow("#NAME?")]
    [DataRow("#NUM!")]
    [DataRow("#NULL!")]
    public void Errors_KeepTheirToken(string token)
    {
        (ChartValues values, string codes) = Read("<c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>" + token + "</c:v></c:pt>");
        Assert.AreEqual((new ChartValue(ChartValueKind.Error, 0, token, null), string.Empty), (values[0], codes));
    }

    [TestMethod]
    [DataRow("INF", "")]
    [DataRow("-INF", "")]
    [DataRow("NaN", "")]
    [DataRow("", "")]
    [DataRow("n/a", "PS1606")]
    [DataRow("1,5", "PS1606")]
    [DataRow("Infinity", "PS1606")]
    [DataRow("1E999", "PS1606")]
    public void OtherTexts_AreBlank(string text, string expected)
    {
        (ChartValues values, string codes) = Read("<c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>" + text + "</c:v></c:pt>");
        Assert.AreEqual((ChartValue.Blank, expected), (values[0], codes));
        Assert.AreEqual(expected.Length == 0 ? null : text, values.Content.NonNumericTexts?[0]);
    }

    [TestMethod]
    [DataRow("<c:ptCount val=\"4\"/><c:pt idx=\"1\"><c:v>5</c:v></c:pt>", "-|5|-|-", "")]
    [DataRow("<c:pt idx=\"3\"><c:v>5</c:v></c:pt><c:pt idx=\"1\"><c:v>4</c:v></c:pt>", "-|4|-|5", "")]
    [DataRow("", "", "")]
    [DataRow("<c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"2\"><c:v>3</c:v></c:pt>", "1|-", "PS1605")]
    [DataRow("<c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"0\"><c:v>9</c:v></c:pt>", "1|-", "PS1605")]
    [DataRow("<c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>NaN</c:v></c:pt><c:pt idx=\"0\"><c:v>9</c:v></c:pt>", "-", "PS1605")]
    [DataRow("<c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"1\"><c:v>2</c:v></c:pt><c:ptCount val=\"1\"/>", "1", "PS1605")]
    [DataRow("<c:ptCount val=\"1\"/><c:pt><c:v>1</c:v></c:pt><c:pt idx=\"-1\"><c:v>1</c:v></c:pt>", "-", "PS1605")]
    [DataRow("<c:ptCount val=\"x\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt>", "1", "PS1602")]
    public void Indices(string xml, string expected, string expectedCodes)
    {
        (ChartValues values, string codes) = Read(xml);
        string text = string.Join('|', Enumerable.Range(0, values.PointCount).Select(index => values[index].Kind == ChartValueKind.Blank ? "-" : values[index].ToString()));
        Assert.AreEqual((expected, expectedCodes), (text, codes));
    }

    [TestMethod]
    public void Formats_OfTheCacheAndOfPoints()
    {
        (ChartValues values, _) = Read("<c:formatCode>0.0\" a_x0009_\"</c:formatCode><c:ptCount val=\"2\"/><c:pt idx=\"0\" formatCode=\"0%\"><c:v>1</c:v></c:pt><c:pt idx=\"1\"><c:v>1</c:v></c:pt>");
        Assert.AreEqual(("0.0\" a\t\"", "0%", null), (values.FormatCode, values[0].FormatCode, values[1].FormatCode));
    }

    [TestMethod]
    public void UnknownContentOfAPoint_IsKeptByItsIndex()
    {
        (ChartValues values, string codes) = Read("<c:ptCount val=\"4\"/><c:pt idx=\"0\" x:a=\"1\"><c:v>1</c:v></c:pt><c:pt idx=\"2\"><x:b/><c:v>2</c:v><x:c/></c:pt><c:pt idx=\"3\"><c:v>3</c:v></c:pt>");

        Assert.AreEqual(("1|0|2|3", string.Empty), (string.Join('|', Enumerable.Range(0, 4).Select(index => values[index].Number)), codes));
        Assert.AreEqual("pt:0:0 pt:0:2", string.Join(' ', values.KeptChildren.Keys.Order(System.StringComparer.Ordinal)));
        Assert.HasCount(2, values.KeptChildren["pt:0:2"].Preserved);
    }

    [TestMethod]
    [DataRow("<c:pt idx=\"0\"/>", "-", 0)]
    [DataRow("<c:pt idx=\"0\"></c:pt>", "-", 0)]
    [DataRow("<c:pt idx=\"0\"><!--a--> <c:v/> </c:pt>", "-", 0)]
    [DataRow("<c:pt idx=\"0\"><!--a--> <c:v>1</c:v><?b?> </c:pt>", "1", 0)]
    [DataRow("<c:pt idx=\"0\"><c:v>1</c:v><c:v>2</c:v></c:pt>", "1", 1)]
    [DataRow("<c:pt idx=\"0\"><v>9</v><c:v>1</c:v></c:pt>", "1", 1)]
    [DataRow("<c:pt idx=\"0\"><x:b><c:v>9</c:v></x:b><x:c/><c:v>1<x:d>8</x:d></c:v></c:pt>", "1", 2)]
    public void ContentOfAPoint_IsItsFirstValue_AndTheRestIsKept(string point, string expected, int kept)
    {
        (ChartValues values, _) = Read("<c:ptCount val=\"2\"/>" + point + "<c:pt idx=\"1\"><c:v>7</c:v></c:pt>");

        Assert.AreEqual((expected, 7d), (values[0].Kind == ChartValueKind.Blank ? "-" : values[0].ToString(), values[1].Number));
        Assert.AreEqual(kept, values.KeptChildren.TryGetValue("pt:0:0", out KeptChartContent? content) ? content.Preserved.Count : 0);
    }

    [TestMethod]
    public void SecondCountAfterThePoints_IsNotRead()
    {
        (ChartValues values, _) = Read("<c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"1\"><c:v>2</c:v></c:pt><c:ptCount val=\"1\"/>");
        Assert.AreEqual((2, 2d), (values.PointCount, values[1].Number));
    }

    private static (ChartValues Values, string Codes) Read(string content)
    {
        ChartDeck deck = DataSourceReadTests.Deck("<c:val><c:numRef><c:f>A1</c:f><c:numCache>" + content + "</c:numCache></c:numRef></c:val>");
        ChartValues values = deck.LoadChart().Series.Single().Values;
        return (values, deck.Codes);
    }
}
