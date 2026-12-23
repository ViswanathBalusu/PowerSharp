// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Charts;

/// <summary>Charts are drawn as shapes and text in SVG and PDF, never as pictures (T17.27.08). No chart of the visual corpus has an effect or a picture of its own.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHR-039")]
[Requirement("FR-CHR-215")]
public sealed class ChartVectorExportTests
{
    [TestMethod]
    [Timeout(180_000, CooperativeCancellation = true)]
    [DataRow("charts-default")]
    [DataRow("charts-labels")]
    [DataRow("charts-axes")]
    [DataRow("charts-title-legend")]
    [DataRow("charts-view3d")]
    public void Charts_HaveNoPictures(string name)
    {
        CorpusFile? file = CorpusApi.Query("feature:" + name).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus cache has no file with the tag feature:{name}; run: {CorpusApi.FetchCommand}");
        }

        using var stream = new MemoryStream(file!.ReadAllBytes());
        using var deck = Presentation.Load(stream);
        List<string> faults = [];
        foreach (Slide slide in deck.Slides)
        {
            int number = deck.Slides.IndexOf(slide) + 1;
            string svg = slide.ToSvgString();
            Assert.Contains("<path", svg);
            if (svg.Contains("<image", StringComparison.Ordinal))
            {
                faults.Add($"SVG of slide {number}");
            }

            // The dictionary of a stream is never compressed, so the type of a picture can be read.
            using var pdf = new MemoryStream();
            _ = slide.SaveAsPdf(pdf);
            string text = Encoding.Latin1.GetString(pdf.ToArray()).Replace(" ", "", StringComparison.Ordinal);
            Assert.Contains("%PDF-", text);
            if (text.Contains("/Subtype/Image", StringComparison.Ordinal))
            {
                faults.Add($"PDF of slide {number}");
            }
        }

        Assert.IsEmpty(faults, string.Join(", ", faults));
    }
}
