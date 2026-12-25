// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
public sealed class AddChartSourcesTests
{
    private const string Head = """ "op": "addChart", "slide": "#", "bounds": { "x": "1in", "y": "1in", "width": "6in", "height": "4in" }, """;

    private static string Text(string members)
    {
        return "{" + Head + members + "}";
    }

    private static (Presentation Deck, ApplyResult Result) Add(string members)
    {
        Presentation deck = ChartOps.Load(ChartOps.Package());
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        return (deck, ChartOps.Apply(deck, Text(members).Replace("#", slide, System.StringComparison.Ordinal)));
    }

    private static Chart Added(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Last().Chart;
    }

    private static string Data(Chart chart)
    {
        string categories = chart.Series.Count == 0 ? string.Empty
            : string.Join(',', Enumerable.Range(0, chart.Series[0].Categories.PointCount).Select(i => chart.Series[0].Categories[i].Text));
        return categories + "|" + string.Join(';', chart.Series.Select(static series =>
            series.GetEffectiveName() + "=" + string.Join(',', Enumerable.Range(0, series.Values.PointCount).Select(i => series.Values[i].Number.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
    }

    [TestMethod]
    [DataRow(""" "type": "clusteredColumn", "data": { "categories": ["Q1", "Q2"], "series": [ { "name": "North", "values": [1, 2] }, { "name": "South", "values": [3, 4] } ] } """)]
    [DataRow(""" "type": "clusteredColumn", "csv": "k,North,South\r\nQ1,1,3\r\nQ2,2,4" """)]
    [DataRow(""" "type": "clusteredColumn", "json": { "value": { "rows": [ { "k": "Q1", "North": 1, "South": 3 }, { "k": "Q2", "North": 2, "South": 4 } ] }, "pointer": "/rows" } """)]
    public void EverySourceGivesTheSameChart(string members)
    {
        (Presentation deck, ApplyResult result) = Add(members);
        using (deck)
        {
            Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
            Assert.AreEqual("Q1,Q2|North=1,2;South=3,4", Data(Added(deck)));
            Assert.AreEqual(Box(), Added(deck).Frame.GetSlideBounds());
        }
    }

    [TestMethod]
    public void ATableIsASource()
    {
        Presentation deck = ChartOps.Load(ChartOps.Package());
        using (deck)
        {
            Table table = deck.Slides[0].Shapes.Shapes.AddTable(2, 2, new Rect2D(Length.Zero, Length.Zero, Length.FromInches(3), Length.FromInches(1)));
            table[0, 1].TextBody!.SetText("North");
            table[1, 0].TextBody!.SetText("Q1");
            table[1, 1].TextBody!.SetText("7");
            string slide = ElementRef.Of(deck.Slides[0]).ToString();
            string members = """ "type": "clusteredColumn", "tableRef": "~" """.Replace("~", ElementRef.Of(table).ToString(), System.StringComparison.Ordinal);
            ApplyResult result = ChartOps.Apply(deck, Text(members).Replace("#", slide, System.StringComparison.Ordinal));
            Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
            Assert.AreEqual("Q1|North=7", Data(Added(deck)));
        }
    }

    [TestMethod]
    public void OptionsAreWritten()
    {
        (Presentation deck, ApplyResult result) = Add(""" "type": "line", "csv": "k,North\r\nQ1,1", "title": "Sales", "legend": "top", "numberFormat": "0.0", "altText": "summary", "dataLabels": { "show": { "value": true } } """);
        using (deck)
        {
            Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
            Chart chart = Added(deck);
            Assert.AreEqual("Sales", chart.Title!.GetEffectiveText());
            Assert.AreEqual(LegendPosition.Top, chart.Legend!.Position);
            Assert.AreEqual("0.0", chart.Series[0].Values.FormatCode);
            Assert.AreEqual(chart.CreateSummary().AltText, chart.Frame.AltText);
            Assert.IsTrue(chart.PlotArea.Groups[0].DataLabels!.ShowValue);
        }
    }

    [TestMethod]
    public void ADryRunAndUndoLeaveTheDeck()
    {
        byte[] package = ChartOps.Package();
        using Presentation deck = ChartOps.Load(package);
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        string operation = Text(""" "type": "clusteredColumn", "csv": "k,a\r\nx,1" """).Replace("#", slide, System.StringComparison.Ordinal);
        _ = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
        byte[] before = Formats.Pptx.Charts.ChartDeck.Save(deck);

        _ = ChartOps.Apply(deck, operation, new ApplyOptions(DryRun: true));
        CollectionAssert.AreEqual(before, Formats.Pptx.Charts.ChartDeck.Save(deck));
        _ = ChartOps.Apply(deck, operation);
        Assert.IsNotNull(deck.History!.Undo());
        Assert.HasCount(1, deck.Slides[0].Shapes.Shapes.OfType<ChartFrame>().ToList());
    }

    [TestMethod]
    [DataRow(""" "type": "clusteredColumn" """, "PSA1602", "")]
    [DataRow(""" "type": "clusteredColumn", "csv": "k,a\r\nx,one" """, "PSA1605", "/csv")]
    [DataRow(""" "type": "pyramidChart", "csv": "k,a\r\nx,1" """, "PSA1601", "/type")]
    [DataRow(""" "type": "clusteredColumn", "csv": "k,a\r\nx,1", "style": 49 """, "PSA1620", "/style")]
    [DataRow(""" "type": "clusteredColumn", "csv": "k,a\r\nx,1", "legend": "middle" """, "PSA1602", "/legend")]
    [DataRow(""" "type": "bubble", "data": { "series": [ { "values": [1], "xValues": [1] } ] } """, "PSA1602", "")]
    public void WhatCannotBeBuiltIsRefused(string members, string code, string at)
    {
        (Presentation deck, ApplyResult result) = Add(members);
        using (deck)
        {
            Assert.AreEqual(ApplyStatus.Rejected, result.Status);
            Assert.AreEqual(code, result.Errors[0].Code, ChartOps.Errors(result));
            StringAssert.EndsWith(result.Errors[0].JsonPointer, at, System.StringComparison.Ordinal);
            Assert.HasCount(1, deck.Slides[0].Shapes.Shapes.OfType<ChartFrame>().ToList());
        }
    }

    private static Rect2D Box()
    {
        return new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));
    }
}
