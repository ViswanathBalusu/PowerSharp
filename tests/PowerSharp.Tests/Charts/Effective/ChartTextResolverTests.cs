// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Charts.Effective;

/// <summary>TR-CHM-010, T16.16.04: the text of charts, with the defaults that PowerPoint 16.0 build 20625 showed.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-195")]
[Requirement("FR-CHM-196")]
public sealed class ChartTextResolverTests
{
    private const string Title = "<c:title><c:overlay val=\"0\"/></c:title>";
    private const string RichTitle = "<c:title><c:tx><c:rich><a:bodyPr/><a:p>{0}<a:r><a:t>T</a:t></a:r></a:p></c:rich></c:tx></c:title>";

    private static string Text(Chart chart, EffectiveRunProperties text)
    {
        return FormattableString.Invariant($"{text.Size.ToPoints():0.##} {(text.Bold ? "bold" : "regular")} {text.Latin.Typeface} {ChartStyleDeck.Hex(chart, text.Fill)}");
    }

    private static string Space(string attributes, string children = "")
    {
        return "<c:txPr><a:bodyPr/><a:p><a:pPr><a:defRPr " + attributes + ">" + children + "</a:defRPr></a:pPr></a:p></c:txPr>";
    }

    private static Chart Load(string space = "", string title = Title, int style = 2, string? appVersion = null)
    {
        Chart chart = ChartStyleDeck.Load(style: style, space: space, inChart: title, appVersion: appVersion);
        _ = chart.PlotArea.Axes[0].SetTitle("X");
        _ = chart.ShowLegend();
        _ = chart.PlotArea.ShowDataTable();
        return chart;
    }

    [TestMethod]
    [DataRow(2, null, "10 bold Minor 000000", "10 bold Minor 000000", "10 regular Minor 000000")]
    [DataRow(42, null, "10 bold Minor FFFFFF", "10 bold Minor FFFFFF", "10 regular Minor FFFFFF")]
    [DataRow(2, "12.0000", "18 bold Minor 000000", "10 bold Minor 000000", "10 regular Minor 000000")]
    public void Defaults_AreThoseOfPowerPoint(int style, string? appVersion, string title, string axisTitle, string other)
    {
        Chart chart = Load(style: style, appVersion: appVersion);
        ChartAxis axis = chart.PlotArea.Axes[0];
        Assert.AreEqual(title, Text(chart, chart.Title!.TextFormat.GetEffective()));
        Assert.AreEqual(axisTitle, Text(chart, axis.Title!.TextFormat.GetEffective()));
        foreach (ChartTextFormat format in new[] { chart.TextFormat, axis.TextFormat, chart.Legend!.TextFormat, chart.PlotArea.DataTable!.TextFormat, chart.Series[0].GetOrCreateDataLabels().TextFormat })
        {
            Assert.AreEqual(other, Text(chart, format.GetEffective()));
        }

        Assert.AreEqual(other, Text(chart, chart.GetEffective().Axes[0].TickLabels));
    }

    [TestMethod]
    [DataRow("sz=\"1000\"", "12 bold", "10 bold", "10 regular")]
    [DataRow("sz=\"700\"", "8.4 bold", "7 bold", "7 regular")]
    [DataRow("sz=\"2000\" b=\"0\"", "24 regular", "20 regular", "20 regular")]
    [DataRow("b=\"1\"", "10 bold", "10 bold", "10 bold")]
    public void TheChartSpace_ReachesEveryText(string attributes, string title, string axisTitle, string legend)
    {
        Chart chart = Load(Space(attributes));
        Assert.StartsWith(title, Text(chart, chart.Title!.TextFormat.GetEffective()));
        Assert.StartsWith(axisTitle, Text(chart, chart.PlotArea.Axes[0].Title!.TextFormat.GetEffective()));
        Assert.StartsWith(legend, Text(chart, chart.Legend!.TextFormat.GetEffective()));
    }

    [TestMethod]
    public void RichText_TakesTheChartOnlyWithDefaults()
    {
        Chart bare = Load(Space("sz=\"1000\" b=\"1\""), RichTitle.Replace("{0}", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual("18 regular Arial 000000", Text(bare, ((Run)bare.Title!.Text!.Rich!.Paragraphs[0].Items[0]).GetEffective()));

        Chart chart = Load(Space("sz=\"1000\" i=\"1\""), RichTitle.Replace("{0}", "<a:pPr><a:defRPr b=\"0\"/></a:pPr>", StringComparison.Ordinal));
        var run = (Run)chart.Title!.Text!.Rich!.Paragraphs[0].Items[0];
        EffectiveRunProperties text = run.GetEffective();
        Assert.AreEqual(("12 regular Minor 000000", true), (Text(chart, text), text.Italic));
        Assert.AreEqual((SourceLevel.Declared, SourceLevel.Inherited, SourceLevel.BuiltInDefault), (text.Explain(RunProperty.Bold).Source, text.Explain(RunProperty.Italic).Source, text.Explain(RunProperty.Fill).Source));
        run.Properties.Size = Length.FromPoints(30);
        Assert.AreEqual(Length.FromPoints(30), run.GetEffective().Size);
    }

    // Measured: the first paragraph decides for the whole title, and a file of Office 2007 has 18 pt unless the chart space has a size.
    [TestMethod]
    [DataRow(null, "", true, false, "10 bold", "10 bold")]
    [DataRow(null, "sz=\"1400\"", true, false, "16.8 bold", "16.8 bold")]
    [DataRow(null, "sz=\"1400\"", false, true, "18 regular", "18 regular")]
    [DataRow("12.0000", "", true, false, "18 bold", "18 bold")]
    [DataRow("12.0000", "sz=\"1400\"", true, true, "16.8 bold", "16.8 bold")]
    [DataRow("12.0000", "", false, true, "18 regular", "18 regular")]
    public void RichTitle_FollowsItsFirstParagraph(string? appVersion, string space, bool first, bool second, string expectedFirst, string expectedSecond)
    {
        string title = "<c:title><c:tx><c:rich><a:bodyPr/>" + Paragraph(first) + Paragraph(second) + "</c:rich></c:tx></c:title>";
        Chart chart = Load(space.Length == 0 ? string.Empty : Space(space), title, appVersion: appVersion);
        PowerSharp.RichText.TextBody text = chart.Title!.Text!.Rich!;
        Assert.StartsWith(expectedFirst, Text(chart, ((Run)text.Paragraphs[0].Items[0]).GetEffective()));
        Assert.StartsWith(expectedSecond, Text(chart, ((Run)text.Paragraphs[1].Items[0]).GetEffective()));

        static string Paragraph(bool hasDefaults)
        {
            return "<a:p>" + (hasDefaults ? "<a:pPr><a:defRPr/></a:pPr>" : string.Empty) + "<a:r><a:t>T</a:t></a:r></a:p>";
        }
    }

    [TestMethod]
    public void Chains_FollowTheTableOfTheChapter()
    {
        Chart chart = Load(Space("sz=\"800\""));
        chart.Legend!.TextFormat.DefaultRun.Size = Length.FromPoints(9);
        ChartTextFormat entry = chart.Legend.GetOrCreateEntry(0).GetOrCreateTextFormat();
        Assert.AreEqual(9, entry.GetEffective().Size.ToPoints());

        ChartSeries series = chart.Series[0];
        ChartTextFormat label = series.GetOrCreateDataLabels().GetOrCreateLabel(0).TextFormat;
        Assert.AreEqual(8, label.GetEffective().Size.ToPoints());
        series.Group.GetOrCreateDataLabels().TextFormat.DefaultRun.Size = Length.FromPoints(11);
        Assert.AreEqual(11, label.GetEffective().Size.ToPoints());
        series.DataLabels!.TextFormat.DefaultRun.Size = Length.FromPoints(12);
        Assert.AreEqual(12, label.GetEffective().Size.ToPoints());

        EffectiveExplanation explanation = label.GetEffective().Explain(RunProperty.Size);
        Assert.AreEqual("Declared:Inherit Inherited:Declared Inherited:Declared Inherited:Declared BuiltInDefault:Declared", string.Join(' ', explanation.Steps.Where(static step => step.State != EffectiveStepState.Absent).Select(static step => step.Level + ":" + step.State)));
        Assert.AreEqual(SourceLevel.Inherited, explanation.Source);

        // The text format of an axis is that of its tick labels only.
        chart.PlotArea.Axes[0].TextFormat.DefaultRun.Size = Length.FromPoints(14);
        Assert.AreEqual(8, chart.PlotArea.Axes[0].Title!.TextFormat.GetEffective().Size.ToPoints());
    }

    [TestMethod]
    public void ThemeFonts_ComeFromTheOverrideOfTheChart()
    {
        Chart chart = Load();
        EffectiveRunProperties text = chart.Legend!.TextFormat.GetEffective();
        Assert.AreEqual(("Minor", "MinorEast"), (text.Latin.Typeface, text.EastAsian.Typeface));

        FontScheme fonts = chart.GetEffective().Theme!.Fonts;
        fonts.Minor.EastAsian = new ThemeFont("OtherEast");
        chart.LoadThemeOverride(new ThemeOverride { Fonts = fonts });
        chart.RoundedCorners = !chart.RoundedCorners;
        Assert.AreEqual("OtherEast", chart.Legend.TextFormat.GetEffective().EastAsian.Typeface);
        chart.Legend.TextFormat.DefaultRun.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
        Assert.AreEqual("Major", chart.Legend.TextFormat.GetEffective().Latin.Typeface);
    }

    [TestMethod]
    public void TheLanguage_IsThatOfTheRunThenOfTheChartThenOfThePresentation()
    {
        Chart chart = Load();
        Assert.AreEqual("en-US", chart.TextFormat.GetEffective().Language);
        chart.EditingLanguage = "de-DE";
        Assert.AreEqual("de-DE", chart.Legend!.TextFormat.GetEffective().Language);
        chart.Legend.TextFormat.DefaultRun.Language = "fr-FR";
        Assert.AreEqual("fr-FR", chart.Legend.TextFormat.GetEffective().Language);
    }

    [TestMethod]
    public void SetTextProperties_SetsTheChartAndClearsWhenAsked()
    {
        Chart chart = Load(title: RichTitle.Replace("{0}", "<a:pPr><a:defRPr sz=\"4000\" b=\"0\"/></a:pPr>", StringComparison.Ordinal));
        chart.Legend!.TextFormat.DefaultRun.Size = Length.FromPoints(9);
        chart.Legend.TextFormat.DefaultRun.Bold = true;
        chart.TextFormat.DefaultRun.Italic = true;
        var wanted = new RunProperties { Size = Length.FromPoints(14) };

        chart.SetTextProperties(wanted);
        Assert.AreEqual((14, 9), (chart.PlotArea.Axes[0].TextFormat.GetEffective().Size.ToPoints(), chart.Legend.TextFormat.GetEffective().Size.ToPoints()));
        Assert.IsTrue(chart.TextFormat.DefaultRun.Italic);

        chart.SetTextProperties(wanted, clearOverrides: true);
        EffectiveRunProperties legend = chart.Legend.TextFormat.GetEffective();
        Assert.AreEqual((14, true), (legend.Size.ToPoints(), legend.Bold));
        EffectiveRunProperties title = ((Run)chart.Title!.Text!.Rich!.Paragraphs[0].Items[0]).GetEffective();
        Assert.AreEqual((16.8, false), (title.Size.ToPoints(), title.Bold));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => chart.SetTextProperties(null!));
    }
}
