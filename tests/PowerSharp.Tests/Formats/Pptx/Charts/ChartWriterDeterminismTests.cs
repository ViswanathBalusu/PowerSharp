// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Equal charts give equal bytes (T16.06.06).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-137")]
[Requirement("SR-CHM-133")]
public sealed class ChartWriterDeterminismTests
{
    [TestMethod]
    [DataRow("charts-bar-line-area")]
    [DataRow("charts-pie-xy-stock-surface")]
    public void ChangedChartsOfPowerPoint_HaveTheSameBytes_UnderEachCulture(string name)
    {
        CorpusFile? file = CorpusApi.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + CorpusApi.FetchCommand);
        }

        byte[] package = file.ReadAllBytes();
        AssertSameBytes(package);
    }

    [TestMethod]
    public void ChangedChart_HasTheSameBytes_UnderEachCulture()
    {
        AssertSameBytes(ChartSaveIntegrationTests.WithParts().Build());
    }

    [TestMethod]
    public void Guids_ComeFromThePartAndThePlace()
    {
        Guid first = ChartGuidFactory.Create("/ppt/charts/chart1.xml", "c:chartSpace/c:chart/c:title", 0);

        Assert.AreEqual(first, ChartGuidFactory.Create("/ppt/Charts/Chart1.xml", "c:chartSpace/c:chart/c:title", 0));
        Assert.AreEqual((8, 2), (first.Version, first.Variant >> 2));
        Guid[] others =
        [
            first,
            ChartGuidFactory.Create("/ppt/charts/chart2.xml", "c:chartSpace/c:chart/c:title", 0),
            ChartGuidFactory.Create("/ppt/charts/chart1.xml", "c:chartSpace/c:chart/c:legend", 0),
            ChartGuidFactory.Create("/ppt/charts/chart1.xml", "c:chartSpace/c:chart/c:title", 1),
        ];
        Assert.HasCount(4, others.Distinct());
    }

    private static void AssertSameBytes(byte[] package)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            byte[]? first = null;
            foreach (string separator in new[] { ".", ",", "~" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(string.Empty) { NumberFormat = { NumberDecimalSeparator = separator, NegativeSign = separator + "-" } };
                using Presentation deck = PageRoundTrip.Load(package);
                foreach (ChartFrame frame in deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<ChartFrame>())
                {
                    frame.Chart.RoundedCorners = !frame.Chart.RoundedCorners;
                }

                byte[] saved = ChartDeck.Save(deck);
                first ??= saved;
                foreach (string part in ChartDeck.Parts(first, "ppt/charts/").Split(' '))
                {
                    CollectionAssert.AreEqual(ChartDeck.Bytes(first, "ppt/charts/" + part), ChartDeck.Bytes(saved, "ppt/charts/" + part), part);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
