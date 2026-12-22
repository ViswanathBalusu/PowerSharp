// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The decks with charts that PowerPoint saved (S16.04, S16.05): every chart has a model without a diagnostic, and a save after an edit elsewhere on the slides copies its parts.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-CHM-410")]
[Requirement("SR-CHM-031")]
public sealed class ChartCorpusTests
{
    [TestMethod]
    [DataRow("charts-bar-line-area")]
    [DataRow("charts-pie-xy-stock-surface")]
    public void TheChartsOfPowerPoint_AreInTheModel_AndSurviveASave(string name)
    {
        CorpusFile? file = CorpusApi.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + CorpusApi.FetchCommand);
        }

        byte[] package = file.ReadAllBytes();
        var sink = new CollectingDiagnosticsSink();
        using Presentation deck = PageRoundTrip.Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        ChartFrame[] frames = [.. deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<ChartFrame>()];

        Assert.HasCount(deck.Slides.Count, frames);
        foreach (ChartFrame frame in frames)
        {
            Assert.IsTrue(frame.Chart.IsReadable, frame.Name);
            Assert.IsNotEmpty(frame.Chart.Series, frame.Name);
            Assert.IsFalse(frame.Chart.IsChanged, frame.Name);

            // The generator names each frame by the XlChartType value that it asked PowerPoint for.
            ChartGroup group = frame.Chart.PlotArea.Groups[0];
            Assert.AreEqual(Expected(frame.Name["Chart type ".Length..]), group.Kind.ToString(), frame.Name);
        }

        Assert.AreEqual(string.Empty, string.Join('\n', sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString().StartsWith("PS16", StringComparison.Ordinal)).Select(static diagnostic => $"{diagnostic.Code} {diagnostic.Location}")));
        foreach (Slide slide in deck.Slides)
        {
            slide.Name = "edited";
        }

        byte[] saved = ChartDeck.Save(deck);
        Dictionary<string, byte[]> written = Parts(saved);
        foreach ((string part, byte[] bytes) in Parts(package))
        {
            CollectionAssert.AreEqual(bytes, written[part], part);
        }
    }

    // The group of each XlChartType value. Contours are the surface charts seen from above.
    private static string Expected(string requested)
    {
        return requested switch
        {
            "51" or "52" or "53" or "57" or "58" => "Bar",
            "54" or "60" or "61" or "-4100" => "Bar3D",
            "4" or "63" or "65" => "Line",
            "-4101" => "Line3D",
            "1" or "76" => "Area",
            "-4098" or "79" => "Area3D",
            "5" or "69" => "Pie",
            "-4102" => "Pie3D",
            "68" or "71" => "OfPie",
            "-4120" => "Doughnut",
            "-4151" or "81" or "82" => "Radar",
            "-4169" or "73" or "75" => "Scatter",
            "15" or "87" => "Bubble",
            "88" or "89" => "Stock",
            "83" or "84" => "Surface3D",
            "85" => "Surface",
            _ => "none",
        };
    }

    private static Dictionary<string, byte[]> Parts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return zip.Entries.Where(static entry => !entry.FullName.Contains("_rels", StringComparison.Ordinal)
            && (entry.FullName.StartsWith("ppt/charts/", StringComparison.Ordinal) || entry.FullName.StartsWith("ppt/embeddings/", StringComparison.Ordinal)))
            .ToDictionary(static entry => entry.FullName, entry => ChartDeck.Bytes(package, entry.FullName), StringComparer.Ordinal);
    }
}
