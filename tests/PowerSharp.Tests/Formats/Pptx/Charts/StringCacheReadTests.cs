// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Texts in caches and literals, and the levels of categories (T16.07.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-044")]
[Requirement("SR-CHM-045")]
[Requirement("SR-CHM-046")]
[Requirement("FR-CHM-080")]
public sealed class StringCacheReadTests
{
    [TestMethod]
    [DataRow("a_x000A_b", "a\nb")]
    [DataRow("_x005F_x0041_", "_x0041_")]
    [DataRow("  two  spaces ", "  two  spaces ")]
    [DataRow("   ", "   ")]
    [DataRow("line\n\tbreak", "line\n\tbreak")]
    [DataRow("", "")]
    [DataRow("#N/A", "#N/A")]
    public void Texts_AreDecoded_AndKeepTheirWhiteSpace(string file, string expected)
    {
        ChartDeck deck = DataSourceReadTests.Deck("<c:cat><c:strRef><c:f>A1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>" + file + "</c:v></c:pt></c:strCache></c:strRef></c:cat>");
        ChartValues categories = deck.LoadChart().Series.Single().Categories;

        Assert.AreEqual((1, new ChartValue(ChartValueKind.Text, 0, expected, null), string.Empty), (categories.PointCount, categories[0], deck.Codes));
    }

    [TestMethod]
    [DataRow("<c:ptCount val=\"3\"/><c:pt idx=\"1\"><c:v>b</c:v></c:pt>", "-|b|-", "")]
    [DataRow("<c:pt idx=\"2\"><c:v>c</c:v></c:pt><c:pt idx=\"0\"><c:v>a</c:v></c:pt>", "a|-|c", "")]
    [DataRow("<c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt><c:pt idx=\"0\"><c:v>b</c:v></c:pt><c:pt idx=\"9\"><c:v>c</c:v></c:pt>", "a", "PS1605")]
    public void Indices(string xml, string expected, string codes)
    {
        ChartDeck deck = DataSourceReadTests.Deck("<c:cat><c:strLit>" + xml + "</c:strLit></c:cat>");
        ChartValues categories = deck.LoadChart().Series.Single().Categories;

        Assert.AreEqual((expected, codes), (Level(categories, 0), deck.Codes));
    }

    [TestMethod]
    public void Levels_GoFromTheAxisOutwards()
    {
        ChartDeck deck = DataSourceReadTests.Deck("<c:cat><c:multiLvlStrRef><c:f>A1:C4</c:f><c:multiLvlStrCache><c:ptCount val=\"4\"/>"
            + "<c:lvl><c:pt idx=\"0\"><c:v>Q1</c:v></c:pt><c:pt idx=\"1\"><c:v>Q2</c:v></c:pt><c:pt idx=\"2\"><c:v>Q3</c:v></c:pt><c:pt idx=\"3\"><c:v>Q4</c:v></c:pt></c:lvl>"
            + "<c:lvl x:a=\"1\"><c:pt idx=\"0\"><c:v>H1</c:v></c:pt><c:pt idx=\"2\"><c:v>H2</c:v></c:pt></c:lvl><c:lvl><c:pt idx=\"0\"><c:v>2026</c:v></c:pt></c:lvl></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>");
        Chart chart = deck.LoadChart();
        ChartValues categories = chart.Series.Single().Categories;

        Assert.AreEqual((3, 4, string.Empty), (categories.LevelCount, categories.PointCount, deck.Codes));
        Assert.AreEqual("Q1|Q2|Q3|Q4 H1|-|H2|- 2026|-|-|-", $"{Level(categories, 0)} {Level(categories, 1)} {Level(categories, 2)}");
        Assert.AreEqual("H1 0 2, H2 2 2", string.Join(", ", chart.Data.Categories.GetGroups(1).Select(static group => $"{group.Label} {group.Start} {group.Count}")));
        Assert.IsTrue(categories.KeptChildren["lvl:1"].HasPreserved);
    }

    private static string Level(ChartValues values, int level)
    {
        return string.Join('|', Enumerable.Range(0, values.PointCount).Select(index => values.GetValue(index, level) is { Kind: ChartValueKind.Text, Text: { } text } ? text : "-"));
    }
}
