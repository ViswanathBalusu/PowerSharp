// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>References, caches and literals written from the model (T16.07.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-042")]
[Requirement("SR-CHM-044")]
[Requirement("SR-CHM-045")]
[Requirement("SR-CHM-047")]
[Requirement("FR-CHM-067")]
public sealed class DataSourceRoundTripTests
{
    private const string OneText = "<c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt>";

    private static string Series(string content)
    {
        int name = content.IndexOf("</c:tx>", System.StringComparison.Ordinal);
        int position = name < 0 ? 0 : name + "</c:tx>".Length;
        return "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + content.Insert(position, "<c:invertIfNegative val=\"1\"/>") + "</c:ser>";
    }

    private static string Write(Chart chart)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), "ser").Replace("<c:invertIfNegative val=\"0\"/>", string.Empty);
    }

    [TestMethod]
    [DataRow("<c:tx><c:strRef><c:f>Sheet1!$B$1</c:f><c:strCache>" + OneText + "<c:extLst><c:ext uri=\"{a}\"/></c:extLst></c:strCache><c:extLst><c:ext uri=\"{b}\"/></c:extLst></c:strRef></c:tx>", DisplayName = "a name")]
    [DataRow("<c:tx><c:v>a_x0001_b</c:v></c:tx>", DisplayName = "a literal name")]
    [DataRow("<c:cat><c:strRef><c:f>A1:A3</c:f><c:strCache><c:ptCount val=\"3\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt><c:pt idx=\"2\"><c:v/></c:pt></c:strCache></c:strRef></c:cat>", DisplayName = "texts")]
    [DataRow("<c:cat><c:strLit>" + OneText + "</c:strLit></c:cat>", DisplayName = "literal texts")]
    [DataRow("<c:cat><c:multiLvlStrRef><c:f>A1:B2</c:f><c:multiLvlStrCache><c:ptCount val=\"2\"/><c:lvl><c:pt idx=\"0\"><c:v>a</c:v></c:pt><c:pt idx=\"1\"><c:v>b</c:v></c:pt></c:lvl><c:lvl><c:pt idx=\"0\"><c:v>c</c:v></c:pt></c:lvl></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>", DisplayName = "levels")]
    [DataRow("<c:val><c:numRef><c:f>B1:B5</c:f><c:numCache><c:formatCode>0.0</c:formatCode><c:ptCount val=\"5\"/><c:pt idx=\"0\"><c:v>1.1</c:v></c:pt><c:pt idx=\"2\" formatCode=\"0%\"><c:v>-2</c:v></c:pt><c:pt idx=\"3\"><c:v>#N/A</c:v></c:pt><c:pt idx=\"4\"><c:v>n/a</c:v></c:pt></c:numCache></c:numRef></c:val>", DisplayName = "numbers")]
    [DataRow("<c:val><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val=\"1\"/><c:pt idx=\"0\" x:a=\"1\"><c:v>5</c:v><x:b/></c:pt></c:numLit></c:val>", DisplayName = "unknown content of a point")]
    [DataRow("<c:val><c:strRef><c:f>B1</c:f><c:strCache>" + OneText + "</c:strCache></c:strRef></c:val>", DisplayName = "texts as values")]
    [DataRow("<c:val><c:multiLvlStrRef><c:f>B1</c:f></c:multiLvlStrRef></c:val>", DisplayName = "levels as values")]
    public void ASource_ComesBack(string source)
    {
        Assert.AreEqual(Series(source), Write(DataSourceReadTests.Deck(source).LoadChart()));
    }

    [TestMethod]
    [DataRow("<c:numRef><c:f>B1</c:f></c:numRef>", "<c:numRef><c:f>B1</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"0\"/></c:numCache></c:numRef>")]
    [DataRow("<c:numLit><c:pt idx=\"2\"><c:v>1.1000000000000001</c:v></c:pt><c:pt idx=\"1\"><c:v>INF</c:v></c:pt><c:pt idx=\"0\" formatCode=\"General\"><c:v> 1E1 </c:v></c:pt></c:numLit>", "<c:numLit><c:formatCode>General</c:formatCode><c:ptCount val=\"3\"/><c:pt idx=\"0\"><c:v>10</c:v></c:pt><c:pt idx=\"2\"><c:v>1.1</c:v></c:pt></c:numLit>")]
    public void ACache_IsWrittenInItsNormalForm(string read, string written)
    {
        Assert.AreEqual(Series("<c:val>" + written + "</c:val>"), Write(DataSourceReadTests.Deck("<c:val>" + read + "</c:val>").LoadChart()));
    }

    [TestMethod]
    public void EditedContent_GetsTheElementThatFits()
    {
        Chart chart = DataSourceReadTests.Deck("<c:cat><c:strLit>" + OneText + "</c:strLit></c:cat><c:val><c:numLit><c:ptCount val=\"1\"/><c:pt idx=\"0\" x:a=\"1\"><c:v>5</c:v></c:pt></c:numLit></c:val>").LoadChart();
        ChartSeries series = chart.Series[0];
        series.Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$1", 1, ["b"]));
        var numbers = new NumericValueStore();
        _ = numbers.TryAdd(0, 0.5);
        series.Values.SetContent(ChartValueContent.OfNumbers("Sheet1!$B$1", "0%", 1, numbers));
        const string Values = "<c:val><c:numRef><c:f>Sheet1!$B$1</c:f><c:numCache><c:formatCode>0%</c:formatCode><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>0.5</c:v></c:pt></c:numCache></c:numRef></c:val>";
        Assert.AreEqual(Series("<c:cat><c:strRef><c:f>Sheet1!$A$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>b</c:v></c:pt></c:strCache></c:strRef></c:cat>" + Values), Write(chart));

        series.Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$1:$B$1", 1, ["b"], ["c"]));
        Assert.AreEqual(
            Series("<c:cat><c:multiLvlStrRef><c:f>Sheet1!$A$1:$B$1</c:f><c:multiLvlStrCache><c:ptCount val=\"1\"/><c:lvl><c:pt idx=\"0\"><c:v>b</c:v></c:pt></c:lvl><c:lvl><c:pt idx=\"0\"><c:v>c</c:v></c:pt></c:lvl></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>" + Values),
            Write(chart));
    }

    [TestMethod]
    public void NewContent_TakesThePlaceOfAKeptSource()
    {
        Chart chart = DataSourceReadTests.Deck("<c:val><c:multiLvlStrRef><c:f>B1</c:f></c:multiLvlStrRef></c:val>").LoadChart();
        chart.Series[0].Values.SetContent(ChartValueContent.OfNumbers(null, null, 0, new NumericValueStore()));
        Assert.AreEqual(Series("<c:val><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val=\"0\"/></c:numLit></c:val>"), Write(chart));
    }
}
