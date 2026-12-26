// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Conversions of a file that is itself the result of a conversion (T34.12.07, TR-LOW-002): the faults that the conversion matrix found with charts, addresses of files outside the document, templates and comments without
/// a date.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LOW-002")]
public sealed class RepeatedConversionTests
{
    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_chart = "urn:oasis:names:tc:opendocument:xmlns:chart:1.0";
    private static readonly XNamespace s_meta = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";
    private static readonly Rect2D s_box = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(5), Length.FromInches(3));

    [TestMethod]
    public void AFlatFileWithAChart_ConvertsToAFlatFileAgain()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, s_box);
        byte[] first = Save(deck, DocumentFormat.Fodp);
        byte[] second = Convert(first, DocumentFormat.Fodp);
        byte[] third = Convert(Convert(second, DocumentFormat.Odp), DocumentFormat.Fodp);

        XElement chart = ChartOf(first);
        foreach (byte[] file in new[] { second, third })
        {
            XElement again = ChartOf(file);
            CollectionAssert.AreEqual(StylesOf(chart), StylesOf(again), "Each automatic style is there once.");
            Assert.AreEqual(chart.Descendants(s_chart + "series").Count(), again.Descendants(s_chart + "series").Count());
            using var read = Presentation.Load(file);
            Assert.AreEqual(ChartType.ClusteredColumn, read.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart.Type);
        }
    }

    [TestMethod]
    [DataRow("../in/m.wav", "../../in/m.wav", "../in/m.wav")]
    [DataRow("m.wav", "../m.wav", "m.wav")]
    [DataRow("https://example.com/m.wav", "https://example.com/m.wav", "https://example.com/m.wav")]
    public void TheAddressOfALinkedFile_StaysTheSame(string target, string inPackage, string inFlatFile)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        _ = slide.Shapes.Shapes.AddAudio(new LinkedMedia(new Uri(target, UriKind.RelativeOrAbsolute)), s_box);
        slide.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(new Blip { Link = new Uri(target.Replace(".wav", ".png", StringComparison.Ordinal), UriKind.RelativeOrAbsolute) }) });

        byte[] file = Save(deck, DocumentFormat.Odp);
        foreach (DocumentFormat format in new[] { DocumentFormat.Odp, DocumentFormat.Fodp, DocumentFormat.Fodp, DocumentFormat.Odp, DocumentFormat.Odp })
        {
            file = Convert(file, format);
            string expected = format == DocumentFormat.Odp ? inPackage : inFlatFile;
            XElement content = format == DocumentFormat.Odp ? Part(file, "content.xml") : Parse(file);
            Assert.AreEqual(expected, (string?)content.Descendants(s_draw + "plugin").Single().Attribute(s_xlink + "href"), format.ToString());
            Assert.IsTrue(content.Descendants(s_draw + "image").Any(image => (string?)image.Attribute(s_xlink + "href") == expected.Replace(".wav", ".png", StringComparison.Ordinal)), format.ToString());
            using var read = Presentation.Load(file);
            Assert.AreEqual(target, ((LinkedMedia)read.Slides[0].Shapes.Shapes.OfType<AudioFrame>().Single().Source).Target.OriginalString);
        }
    }

    [TestMethod]
    [DataRow("", "")]
    [DataRow("../t.otp", "t.otp")]
    [DataRow("https://example.com/t.otp", "https://example.com/t.otp")]
    public void TheAddressOfATemplate_IsNotItsName(string inPackage, string inFlatFile)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]);
        deck.Properties.Extended.Template = "Blue";
        byte[] file = Edit(Save(deck, DocumentFormat.Odp), "meta.xml", text => text.Replace("xlink:href=\"Blue\"", "xlink:href=\"" + inPackage + "\"", StringComparison.Ordinal));
        foreach (DocumentFormat format in new[] { DocumentFormat.Odp, DocumentFormat.Fodp, DocumentFormat.Fodp, DocumentFormat.Odp })
        {
            file = Convert(file, format);
            XElement template = (format == DocumentFormat.Odp ? Part(file, "meta.xml") : Parse(file)).Descendants(s_meta + "template").Single();
            Assert.AreEqual(format == DocumentFormat.Odp ? inPackage : inFlatFile, (string?)template.Attribute(s_xlink + "href"), format.ToString());
            Assert.AreEqual("Blue", (string?)template.Attribute(s_xlink + "title"));
        }

        using var renamed = Presentation.Load(file);
        renamed.Properties.Extended.Template = "Green";
        XElement other = Part(Save(renamed, DocumentFormat.Odp), "meta.xml").Descendants(s_meta + "template").Single();
        Assert.AreEqual("Green", (string?)other.Attribute(s_xlink + "href"), "The address belongs to the other template.");
    }

    [TestMethod]
    [Requirement("SR-DOM-051")]
    [Requirement("SR-DOM-052")]
    public void ACommentWithoutADate_IsWrittenToPptxWithTheDateOfTheDocument()
    {
        var modified = new DateTimeOffset(2025, 4, 5, 6, 7, 8, TimeSpan.Zero);
        var own = new DateTimeOffset(2025, 1, 2, 3, 4, 5, TimeSpan.Zero);
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        CommentAuthor author = deck.CommentAuthors.Add("Reviewer", "R");
        Comment dated = slide.Comments.Add(author, "Dated", new CommentOptions { Created = own });
        dated.AddReply(author, "Reply").Created = null;
        slide.Comments.Add(author, "Undated").Created = null;

        deck.Properties.Core.Modified = modified;
        CollectionAssert.AreEqual(new DateTimeOffset?[] { own, own, modified }, Dates());
        deck.Properties.Core.Modified = null;
        deck.Properties.Core.Created = own.AddDays(1);
        CollectionAssert.AreEqual(new DateTimeOffset?[] { own, own, own.AddDays(1) }, Dates());
        deck.Properties.Core.Created = null;
        CollectionAssert.AreEqual(new DateTimeOffset?[] { own, own, new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) }, Dates());
        Assert.IsNull(slide.Comments[1].Created, "A save does not change the model.");

        DateTimeOffset?[] Dates()
        {
            byte[] file = Save(deck, DocumentFormat.Pptx);
            CollectionAssert.AreEqual(file, Save(deck, DocumentFormat.Pptx));
            using var read = Presentation.Load(file);
            return [.. read.Slides[0].Comments.SelectMany(static comment => comment.Replies.Prepend(comment)).Select(static comment => comment.Created)];
        }
    }

    private static byte[] Save(Presentation deck, DocumentFormat format)
    {
        using var output = new MemoryStream();
        deck.Save(output, format);
        return output.ToArray();
    }

    private static byte[] Convert(byte[] file, DocumentFormat format)
    {
        using var deck = Presentation.Load(file);
        return Save(deck, format);
    }

    private static XElement Parse(byte[] xml)
    {
        return XElement.Load(new MemoryStream(xml));
    }

    private static XElement Part(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        using Stream part = zip.GetEntry(name)!.Open();
        return XElement.Load(part);
    }

    private static byte[] Edit(byte[] package, string name, Func<string, string> edit)
    {
        using var file = new MemoryStream();
        file.Write(package);
        using (var zip = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(name)!;
            string text;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                text = reader.ReadToEnd();
            }

            string edited = edit(text);
            Assert.AreNotEqual(text, edited);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(edited);
        }

        return file.ToArray();
    }

    private static XElement ChartOf(byte[] flat)
    {
        return Parse(flat).Descendants(s_draw + "object").Single().Element(s_office + "document")!;
    }

    private static string[] StylesOf(XElement document)
    {
        return [.. document.Elements(s_office + "automatic-styles").Elements().Select(static style => style.Name.LocalName + " " + (string?)style.Attribute(s_style + "name"))];
    }
}
