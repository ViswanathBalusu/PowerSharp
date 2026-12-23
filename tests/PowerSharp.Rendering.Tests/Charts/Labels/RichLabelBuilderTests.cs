// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.16.03: texts of labels with fields.</summary>
[TestClass]
public sealed class RichLabelBuilderTests
{
    private static TextBody NewText(params DataLabelField[] fields)
    {
        var body = new TextBody();
        Paragraph paragraph = body.Paragraphs.Count > 0 ? body.Paragraphs[0] : body.AddParagraph();
        _ = paragraph.AppendRun("[");
        foreach (DataLabelField field in fields)
        {
            paragraph.InsertItem(paragraph.Items.Count, new TextField(DataLabel.GetFieldType(field), new RunProperties { Bold = true }));
            _ = paragraph.AppendRun(";");
        }

        return body;
    }

    [TestMethod]
    public void Build_AfterAValueChange_HasTheNewTextAndTheFormatting()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)), 1, null, 4, 6);
        DataLabel label = series.GetOrCreateDataLabels().GetOrCreateLabel(1);
        label.ShowValue = true;
        label.SetText(NewText(DataLabelField.Value, DataLabelField.SeriesName, DataLabelField.CategoryName));
        ChartTestDeck.AssertItems("[6;S0;C2;", LabelTestChart.Texts(series.Group));

        series.Values.SetContent(ChartTestDeck.Numbers(4, 8.5));
        TextBody built = RichLabelBuilder.Build(label.Text!.Rich!, DataLabelResolver.Of(series, 1));

        Run[] runs = [.. built.Paragraphs[0].Items.Cast<Run>()];
        ChartTestDeck.AssertItems("[|8.5|;|S0|;|C2|;", runs.Select(static run => run.Text));
        ChartTestDeck.AssertItems("|True||True||True|", runs.Select(static run => run.Properties.Bold));
        Assert.HasCount(3, label.Text.Rich!.Paragraphs[0].Items.OfType<TextField>(), "The text of the file is not changed.");
    }

    [TestMethod]
    public void Build_AllSevenFields_AreRuns()
    {
        using var deck = new ChartTestDeck();
        BubbleChartGroup group = FamilyTestChart.Add(deck, new BubbleChartGroup(), categories: AxisKind.Value);
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 7);
        series.XValues.SetContent(ChartTestDeck.Numbers(3));
        series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartTestDeck.Numbers(9));
        DataLabelField[] fields = Enum.GetValues<DataLabelField>();
        Assert.HasCount(7, fields);

        TextBody built = RichLabelBuilder.Build(NewText(fields), DataLabelResolver.Of(series, 0));

        Assert.IsTrue(built.Paragraphs[0].Items.All(static item => item is Run));
        string text = string.Concat(built.Paragraphs[0].Items.Cast<Run>().Select(static run => run.Text));
        Assert.StartsWith("[7;S0;3;", text);
        Assert.Contains(";9;", text);
    }
}
