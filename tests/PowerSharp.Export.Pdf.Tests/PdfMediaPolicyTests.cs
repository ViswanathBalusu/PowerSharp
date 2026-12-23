// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>T27.19.03: audio and video in a PDF.</summary>
[TestClass]
public sealed class PdfMediaPolicyTests
{
    [TestMethod]
    [Requirement("FR-PDF-402")]
    public void SaveAsPdf_WithMedia_WritesNoMediaBytesAndSaysSoOnce()
    {
        byte[] video = Encoding.ASCII.GetBytes("\0\0\0\u0018ftypmp42 these bytes must not be in the file");
        using Presentation deck = TestDeck.Create(2);
        foreach (Slide slide in deck.Slides)
        {
            _ = slide.Shapes.Shapes.AddVideo(video, new Rect2D(Length.FromPoints(40), Length.FromPoints(60), Length.FromPoints(160), Length.FromPoints(90)), "video/mp4");
        }

        using var output = new MemoryStream();
        PdfExportResult result = deck.SaveAsPdf(output, TestDeck.Plain);
        string text = TestDeck.ExportedPdfText(output.ToArray());

        Assert.HasCount(1, result.Summary.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS2737").ToList());
        Assert.DoesNotContain("ftypmp42", text);
        Assert.AreEqual(0, result.Statistics.EmbeddedFiles);
    }

    [TestMethod]
    public void SaveAsPdf_WithoutMedia_DoesNotReportIt()
    {
        using Presentation deck = TestDeck.Create(1);
        using var output = new MemoryStream();

        PdfExportResult result = deck.SaveAsPdf(output, TestDeck.Plain);

        Assert.IsFalse(result.Summary.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2737"));
    }
}
