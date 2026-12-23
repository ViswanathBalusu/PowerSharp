// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The theme override of a chart (T16.15.03). The fixtures of the backlog (corpus/charts/mapping/theme) are built here: decks never go into git.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-003")]
[Requirement("FR-CHM-005")]
public sealed class ChartThemeOverrideTests
{
    private const string Part = "ppt/theme/themeOverride1.xml";

    private static readonly string[] s_slots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    private static ChartDeck Deck()
    {
        string color = string.Concat(System.Linq.Enumerable.Select(
            s_slots,
            static name => "<a:" + name + "><a:srgbClr val=\"" + (name == "accent1" ? "112233" : "000000") + "\"/></a:" + name + ">"));
        return new ChartDeck
        {
            More = (builder, slide, chart) =>
            {
                _ = builder.AddPart(
                    "/" + Part,
                    "application/vnd.openxmlformats-officedocument.themeOverride+xml",
                    "<a:themeOverride xmlns:a=\"" + RepairDeck.A + "\"><!--kept--><a:clrScheme name=\"Own\">" + color + "</a:clrScheme></a:themeOverride>");
                _ = chart.AddRelationship(RepairDeck.R + "/themeOverride", "../theme/themeOverride1.xml", id: "rId1");
            },
        };
    }

    [TestMethod]
    public void Override_IsRead()
    {
        ChartDeck deck = Deck();
        ThemeOverride themeOverride = deck.LoadChart().ThemeOverride!;
        Assert.AreEqual("Own", themeOverride.Colors!.Name);
        Assert.IsNull(themeOverride.Fonts);
    }

    [TestMethod]
    public void UnchangedOverride_IsCopiedAsItIs_EvenWhenTheChartChanges()
    {
        ChartDeck deck = Deck();
        byte[] package = deck.Build();
        Presentation presentation = deck.Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.RoundedCorners = !chart.RoundedCorners;

        CollectionAssert.AreEqual(ChartDeck.Bytes(package, Part), ChartDeck.Bytes(ChartDeck.Save(presentation), Part));
    }

    [TestMethod]
    public void ChangedOverride_IsWritten()
    {
        Presentation presentation = Deck().Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.ThemeOverride!.Colors!.Name = "Changed";

        byte[] saved = ChartDeck.Save(presentation);

        Assert.Contains("name=\"Changed\"", ChartDeck.Text(saved, Part));
        Assert.AreEqual("themeOverride1.xml", ChartDeck.Parts(saved, "ppt/theme/").Split(' ')[^1]);
        Assert.AreEqual("Changed", ChartDeck.FrameOf(PageRoundTrip.Load(saved, new LoadOptions())).Chart.ThemeOverride!.Colors!.Name);
    }
}
