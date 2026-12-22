// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Where the values of a series come from (T16.07.02), and the limit of their number (FR-CHM-900).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-041")]
[Requirement("SR-CHM-042")]
[Requirement("FR-CHM-060")]
public sealed class DataSourceReadTests
{
    private const string Numbers = "<c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1.5</c:v></c:pt><c:pt idx=\"1\"><c:v>2</c:v></c:pt>";
    private const string Texts = "<c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt><c:pt idx=\"1\"><c:v>b</c:v></c:pt>";

    internal static ChartDeck Deck(string dimensions, string group = "barChart")
    {
        return new ChartDeck { PlotArea = "<c:" + group + "><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + dimensions + "</c:ser>" + ChartDeck.AxisIds + "</c:" + group + ">" + ChartDeck.Axes };
    }

    [TestMethod]
    [DataRow("<c:cat><c:strRef><c:f>A1</c:f><c:strCache>" + Texts + "</c:strCache></c:strRef></c:cat>", ChartValueSource.Reference, "A1", "a b", "StringReference")]
    [DataRow("<c:cat><c:numRef><c:f>(A1,C1)</c:f><c:numCache>" + Numbers + "</c:numCache></c:numRef></c:cat>", ChartValueSource.Reference, "(A1,C1)", "1.5 2", "NumberReference")]
    [DataRow("<c:cat><c:numLit>" + Numbers + "</c:numLit></c:cat>", ChartValueSource.NumberLiterals, null, "1.5 2", "NumberLiteral")]
    [DataRow("<c:cat><c:strLit>" + Texts + "</c:strLit></c:cat>", ChartValueSource.StringLiterals, null, "a b", "StringLiteral")]
    [DataRow("<c:cat><c:multiLvlStrRef><c:f>'[a.xlsx]It''s'!$A$1:$B$2</c:f><c:multiLvlStrCache><c:ptCount val=\"2\"/><c:lvl><c:pt idx=\"0\"><c:v>a</c:v></c:pt></c:lvl></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>", ChartValueSource.Reference, "'[a.xlsx]It''s'!$A$1:$B$2", "a ", "MultiLevelReference")]
    [DataRow("<c:cat/>", ChartValueSource.None, null, "", "None")]
    [DataRow("", ChartValueSource.None, null, "", "None")]
    public void Categories(string xml, ChartValueSource source, string? formula, string values, string element)
    {
        ChartDeck deck = Deck(xml);
        ChartValues categories = deck.LoadChart().Series.Single().Categories;

        Assert.AreEqual((source, formula, values, element), (categories.Source, categories.Formula, Join(categories), categories.Content.Element.ToString()));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    [DataRow("<c:val><c:numRef><c:f>Sales</c:f></c:numRef></c:val>", ChartValueSource.Reference, "Sales", 0, "")]
    [DataRow("<c:val><c:numLit>" + Numbers + "</c:numLit></c:val>", ChartValueSource.NumberLiterals, null, 2, "")]
    [DataRow("<c:val><c:strRef><c:f>B1</c:f><c:strCache>" + Texts + "</c:strCache></c:strRef></c:val>", ChartValueSource.Reference, "B1", 2, "PS1602")]
    [DataRow("<c:val><c:strLit>" + Texts + "</c:strLit></c:val>", ChartValueSource.NumberLiterals, null, 2, "PS1602")]
    [DataRow("<c:val><c:multiLvlStrRef><c:f>B1</c:f></c:multiLvlStrRef></c:val>", ChartValueSource.None, null, 0, "PS1602")]
    public void Values_HaveNoTexts(string xml, ChartValueSource source, string? formula, int count, string codes)
    {
        ChartDeck deck = Deck(xml);
        ChartValues values = deck.LoadChart().Series.Single().Values;

        Assert.AreEqual((source, formula, count, codes), (values.Source, values.Formula, values.PointCount, deck.Codes));
        if (codes.Length > 0)
        {
            Assert.IsTrue(Enumerable.Range(0, count).All(index => values[index] == ChartValue.Blank));
            Assert.AreEqual(count == 0 ? null : "a b", values.Content.NonNumericTexts is { } texts ? string.Join(' ', texts.Values) : null);
            Assert.AreEqual(count == 0, values.HasPreserved);
        }
    }

    [TestMethod]
    public void BubbleSeries_HasThreeDimensions()
    {
        const string Source = "<c:numRef><c:f>{0}</c:f></c:numRef>";
        string xml = "<c:xVal>" + Source.Replace("{0}", "X", System.StringComparison.Ordinal) + "</c:xVal><c:yVal>" + Source.Replace("{0}", "Y", System.StringComparison.Ordinal) + "</c:yVal><c:bubbleSize>" + Source.Replace("{0}", "Z", System.StringComparison.Ordinal) + "</c:bubbleSize><c:val/>";
        ChartSeries series = Deck(xml, "bubbleChart").LoadChart().Series.Single();

        Assert.AreEqual("X Y Z", $"{series.XValues.Formula} {series.YValues.Formula} {series.BubbleSizes!.Formula}");
        Assert.AreEqual("idx order xVal yVal bubbleSize", string.Join(' ', series.ReadChildren));
    }

    [TestMethod]
    public void SecondChoiceAndExtensions_AreKept()
    {
        ChartValues values = Deck("<c:val><c:numRef><c:f x:a=\"1\">B1</c:f><c:extLst><c:ext uri=\"{02D57815-91ED-43cb-92C2-25804820EDAC}\"><x:fullRef/></c:ext></c:extLst></c:numRef><c:numLit/></c:val>").LoadChart().Series.Single().Values;

        Assert.AreEqual("B1", values.Formula);
        Assert.HasCount(1, values.Preserved);
        Assert.AreEqual("f numRef", string.Join(' ', values.KeptChildren.Keys.Order(System.StringComparer.Ordinal)));
        Assert.AreSame(values.Content, values.ReadContent);
        values.SetContent(ChartValueContent.OfNumbers("B2", null, 0, new NumericValueStore()));
        Assert.AreNotSame(values.Content, values.ReadContent);
    }

    [TestMethod]
    [Requirement("FR-CHM-900")]
    [DataRow("<c:ptCount val=\"1000000\"/>")]
    [DataRow("<c:pt idx=\"1000000\"><c:v>1</c:v></c:pt>")]
    [DataRow("<c:ptCount val=\"11\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt>")]
    public void TooManyPoints_LeaveTheChartUnread(string cache)
    {
        AssertTooLarge("<c:val><c:numLit>" + cache + "</c:numLit></c:val>");
    }

    [TestMethod]
    [Requirement("FR-CHM-900")]
    public void Limit_CountsAllSeriesAndAllLevels()
    {
        AssertTooLarge("<c:val><c:numLit><c:ptCount val=\"6\"/></c:numLit></c:val></c:ser><c:ser><c:val><c:numLit><c:ptCount val=\"5\"/></c:numLit></c:val>");
        AssertTooLarge("<c:cat><c:multiLvlStrRef><c:multiLvlStrCache><c:ptCount val=\"4\"/><c:lvl/><c:lvl/><c:lvl/></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>");
        AssertTooLarge("<c:cat><c:multiLvlStrRef><c:multiLvlStrCache><c:lvl><c:pt idx=\"4\"><c:v>a</c:v></c:pt></c:lvl><c:lvl/><c:lvl/></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>");

        // The categories and values of a series are the same points.
        ChartDeck deck = Deck("<c:cat><c:strLit><c:ptCount val=\"10\"/></c:strLit></c:cat><c:val><c:numLit><c:ptCount val=\"10\"/></c:numLit></c:val>");
        Assert.IsTrue(deck.LoadChart(Limits).IsReadable);
    }

    [TestMethod]
    [Requirement("FR-CHM-900")]
    [DataRow("<c:val><c:numLit><c:ptCount val=\"{0}\"/></c:numLit></c:val>")]
    [DataRow("<c:val><c:numLit><c:ptCount val=\"{0}\"/></c:numLit></c:val><c:cat><c:strLit><c:ptCount val=\"5\"/></c:strLit></c:cat>")]
    [DataRow("<c:val><c:numLit><c:pt idx=\"{1}\"><c:v>1</c:v></c:pt></c:numLit></c:val>")]
    [DataRow("<c:cat><c:strLit><c:ptCount val=\"{0}\"/></c:strLit></c:cat>")]
    [DataRow("<c:errBars><c:errValType val=\"cust\"/><c:plus><c:numLit><c:ptCount val=\"{0}\"/></c:numLit></c:plus></c:errBars>")]
    public void TooManyPointsOfADimension_KeepThePart(string xml)
    {
        AssertLimit(xml, 5, ResourceLimits.Server with { MaxChartDimensionPoints = 5 }, "MaxChartDimensionPoints");
    }

    [TestMethod]
    [Requirement("FR-CHM-900")]
    [DataRow("<c:tx><c:v>{2}</c:v></c:tx>")]
    [DataRow("<c:cat><c:strLit><c:pt idx=\"0\"><c:v>{2}</c:v></c:pt></c:strLit></c:cat>")]
    [DataRow("<c:cat><c:strRef><c:f>{2}</c:f></c:strRef></c:cat>")]
    [DataRow("<c:val><c:numLit><c:formatCode>{2}</c:formatCode></c:numLit></c:val>")]
    public void TextThatIsTooLong_KeepsThePart(string xml)
    {
        AssertLimit(xml, 5, ResourceLimits.Server with { MaxChartCacheTextLength = 5 }, "MaxChartCacheTextLength");
    }

    [TestMethod]
    [Requirement("FR-CHM-900")]
    public void TooManySeries_KeepThePart()
    {
        var limits = new LoadOptions { Limits = ResourceLimits.Server with { MaxChartSeries = 1 } };
        Assert.IsTrue(new ChartDeck().LoadChart(limits).IsReadable);
        const string Group = "<c:barChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:barChart>";
        var deck = new ChartDeck { PlotArea = Group + Group + ChartDeck.Axes };
        Assert.IsFalse(deck.LoadChart(limits).IsReadable);
        Assert.Contains("MaxChartSeries", deck.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS1625").Message);
    }

    // The placeholders are a number of points, the index of the last one and a text of that length.
    private static void AssertLimit(string xml, int most, ResourceLimits limits, string name)
    {
        Assert.IsTrue(Deck(Fill(most)).LoadChart(new LoadOptions { Limits = limits }).IsReadable);
        ChartDeck deck = Deck(Fill(most + 1));
        Assert.IsFalse(deck.LoadChart(new LoadOptions { Limits = limits }).IsReadable);
        Assert.Contains(name, deck.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS1625").Message);

        string Fill(int count)
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, xml, count, count - 1, new string('0', count));
        }
    }

    private static LoadOptions Limits { get; } = new() { Limits = ResourceLimits.Server with { MaxChartDataPoints = 10 } };

    private static void AssertTooLarge(string dimensions)
    {
        ChartDeck deck = Deck(dimensions);
        Chart chart = deck.LoadChart(Limits);

        Assert.IsFalse(chart.IsReadable);
        Assert.IsEmpty(chart.Series);
        Assert.AreEqual(1, deck.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS1625" && diagnostic.Message.Contains("MaxChartDataPoints", System.StringComparison.Ordinal)));
    }

    internal static string Join(ChartValues values)
    {
        return string.Join(' ', Enumerable.Range(0, values.PointCount).Select(index => values[index].ToString()));
    }
}
