// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>Drawing a chart changes nothing in the deck: the file that is saved afterwards is the one that is saved without it (T17.01.05).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-CHR-004")]
[Requirement("TR-CHR-004")]
public sealed class ChartRenderRoundTripTests
{
    private const string Chart =
        "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><c:roundedCorners val=\"1\"/><c:chart>"
        + "<c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Drawn title</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea><c:layout/>"
        + "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>North</c:v></c:tx>"
        + "<c:val><c:numLit><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"1\"><c:v>2</c:v></c:pt></c:numLit></c:val></c:ser><c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart>"
        + "<c:catAx><c:axId val=\"1\"/><c:scaling/><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx>"
        + "<c:valAx><c:axId val=\"2\"/><c:scaling/><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx></c:plotArea>"
        + "<c:legend><c:legendPos val=\"r\"/></c:legend><c:plotVisOnly val=\"1\"/></c:chart></c:chartSpace>";

    private const string Frame =
        "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"90\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"6096000\" cy=\"3429000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">"
        + "<c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" r:id=\"rIdChart\"/>"
        + "</a:graphicData></a:graphic></p:graphicFrame>";

    public required TestContext TestContext { get; set; }

    public static IEnumerable<string> Files()
    {
        return Corpus.Query("not hostile and not malformed").Where(static file => file.Format is "pptx" or "pptm" or "potx" or "potm" or "ppsx" or "ppsm").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Save_AfterDrawing_GivesTheSameFile(string id)
    {
        CorpusFile file = Corpus.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + Corpus.FetchCommand);
        }

        byte[] source = file.ReadAllBytes();
        if (HasChart(source))
        {
            _ = Check(source);
        }
    }

    [TestMethod]
    public void Save_AfterDrawingAColumnChart_GivesTheSameFile()
    {
        StringAssert.Contains(Check(NewDeck()), "Drawn title");
    }

    private static bool HasChart(byte[] package)
    {
        using var stream = new MemoryStream(package);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        return zip.Entries.Any(static entry => entry.FullName.StartsWith("ppt/charts/", StringComparison.OrdinalIgnoreCase));
    }

    // Draws every slide and returns what was drawn.
    private string Check(byte[] source)
    {
        byte[] expected;
        using (Presentation untouched = Load(source))
        {
            expected = Save(untouched);
        }

        using Presentation presentation = Load(source);
        var drawn = new List<string>();
        foreach (Slide slide in presentation.Slides)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            drawn.Add(slide.ToSvgString());
        }

        CollectionAssert.AreEqual(expected, Save(presentation));
        return string.Concat(drawn);
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    // A deck with one slide that shows one chart.
    private static byte[] NewDeck()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("ppt/charts/chart1.xml").Open()))
            {
                writer.Write(Chart);
            }

            Change(zip, "ppt/slides/slide1.xml", "</p:spTree>", Frame + "</p:spTree>");
            Change(zip, "ppt/slides/_rels/slide1.xml.rels", "</Relationships>", "<Relationship Id=\"rIdChart\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart\" Target=\"../charts/chart1.xml\"/></Relationships>");
            Change(zip, "[Content_Types].xml", "</Types>", "<Override PartName=\"/ppt/charts/chart1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.chart+xml\"/></Types>");
        }

        return stream.ToArray();
    }

    private static void Change(ZipArchive zip, string part, string old, string with)
    {
        ZipArchiveEntry entry = zip.GetEntry(part)!;
        string text;
        using (var reader = new StreamReader(entry.Open()))
        {
            text = reader.ReadToEnd();
        }

        StringAssert.Contains(text, old);
        entry.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(part).Open());
        writer.Write(text.Replace(old, with, StringComparison.Ordinal));
    }
}
