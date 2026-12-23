// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>A text body inside a connector is preserved as unknown content, and connectors expose no text (T09.11.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-192")]
public sealed class ConnectorTextTests
{
    private const string Body = "<p:txBody><a:bodyPr wrap=\"none\" /><a:lstStyle /><a:p><a:r><a:rPr lang=\"en-US\" /><a:t>Across</a:t></a:r></a:p></p:txBody>";

    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATextBodyOfAConnector_IsWrittenBackWhereItWas(bool forceRewrite)
    {
        byte[] deck = DeckWithConnectorText();

        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx });
        Connector connector = presentation.Slides[0].Shapes.Shapes.OfType<Connector>().Single();
        Assert.IsNotInstanceOfType<ITextBodyOwner>(connector);
        connector.Name = "Renamed";
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = forceRewrite } });

        XElement written = XDocument.Parse(SlideXml(output.ToArray())).Descendants(s_p + "cxnSp").Single();
        Assert.AreEqual("Renamed", written.Element(s_p + "nvCxnSpPr")!.Element(s_p + "cNvPr")!.Attribute("name")!.Value);
        XElement body = written.Element(s_p + "txBody")!;
        Assert.AreEqual("Across", body.Value);
        Assert.AreEqual("nvCxnSpPr spPr txBody", string.Join(" ", written.Elements().Select(static child => child.Name.LocalName).Where(static name => name != "style")));
    }

    private static byte[] DeckWithConnectorText()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        _ = slide.Shapes.Shapes.AddLine(new Point2D(Length.Zero, Length.Zero), new Point2D(Length.FromPoints(100), Length.FromPoints(50)));
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        using var buffer = new MemoryStream();
        buffer.Write(output.ToArray());
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            int end = xml.IndexOf("</p:cxnSp>", StringComparison.Ordinal);
            xml = xml.Insert(end, Body);
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("ppt/slides/slide1.xml").Open(), new UTF8Encoding(false));
            writer.Write(xml);
        }

        return buffer.ToArray();
    }

    private static string SlideXml(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry("ppt/slides/slide1.xml")!.Open());
        return reader.ReadToEnd();
    }
}
