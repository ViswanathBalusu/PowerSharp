// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts;

/// <summary>Readers of an unmodified presentation agree (NFR-CHM-012).</summary>
[TestClass]
public sealed class ChartConcurrencyTests
{
    private static string Read(Presentation presentation)
    {
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        IEnumerable<string> caches = chart.PlotArea.Groups.SelectMany(static group => group.Series)
            .Select(static series => series.Name.PlainText + ":" + series.Values.PointCount);
        return string.Join('|', caches)
            + JsonSerializer.Serialize(chart.CreateSummary(), ChartSerialization.Summary)
            + presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
    }

    [TestMethod]
    public void EightReadersGetWhatOneReaderGets()
    {
        byte[] package = ChartDeck.Save(DataCharts.Small().Presentation!);
        string expected = Read(Presentation.Load(new MemoryStream(package)));
        var shared = Presentation.Load(new MemoryStream(package));
        string[] results = new string[32];

        _ = Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results[i] = Read(shared));

        Assert.IsTrue(results.All(result => result == expected));
    }
}
