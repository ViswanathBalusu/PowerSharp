// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
public sealed class AddChartAutoTests
{
    [TestMethod]
    [DataRow("month,Sales\r\n2026-01-01,1\r\n2026-02-01,2\r\n2026-03-01,3\r\n2026-04-01,4\r\n2026-05-01,5\r\n2026-06-01,6\r\n2026-07-01,7")]
    [DataRow("name,Sales\r\nAlpha,3\r\nBeta,2\r\nGamma,5")]
    [DataRow("k,Share\r\na,40\r\nb,35\r\nc,25")]
    public void TheTypeIsTheFirstRecommendation(string csv)
    {
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        string operation = """{ "op": "addChart", "slide": "#", "bounds": { "x": "1in", "y": "1in", "width": "6in", "height": "4in" }, "type": "auto", "csv": "~" }"""
            .Replace("#", ElementRef.Of(deck.Slides[0]).ToString(), System.StringComparison.Ordinal)
            .Replace("~", csv.Replace("\r\n", "\\r\\n", System.StringComparison.Ordinal), System.StringComparison.Ordinal);
        ApplyResult result = ChartOps.Apply(deck, operation);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ChartOps.Errors(result));
        Chart chart = deck.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Last().Chart;
        Assert.AreEqual(ChartRecommender.Recommend(ChartDataShape.FromCsv(csv))[0].Type, chart.Type);
    }
}
