// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.RichText;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing.Diagnostics;
using LinqLoadOptions = System.Xml.Linq.LoadOptions;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>Decks of one slide with hand-written shapes that hold math, loaded and saved through the public API.</summary>
internal static class MathDeck
{
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    public const string Xfrm = "<a:xfrm><a:off x=\"914400\" y=\"457200\"/><a:ext cx=\"1828800\" cy=\"685800\"/></a:xfrm>";
    public const string Rect = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    public const string Zone = "<a14:m><m:oMath xmlns:m=\"" + OmmlReadHarness.M + "\"><m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f></m:oMath></a14:m>";

    // The namespaces that the slide does not declare, written out as they come back when an element is taken out of the slide.
    private static readonly XNamespace s_a = OmmlReadHarness.A;

    /// <summary>A shape whose text is one paragraph.</summary>
    public static string Shape(string paragraph, int id = 2, string properties = Xfrm + Rect, string name = "S")
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"" + name + "\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr>" + properties + "</p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p>"
            + paragraph + "</a:p></p:txBody></p:sp>";
    }

    /// <summary>The picture fallback that PowerPoint writes for a shape with math.</summary>
    public static string PictureFallback(int id = 2, string name = "S")
    {
        return Shape("<a:r><a:rPr lang=\"en-US\"><a:noFill/></a:rPr><a:t> </a:t></a:r>", id, Xfrm + Rect + "<a:blipFill><a:blip r:embed=\"rId10\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>", name);
    }

    /// <summary>A block with the given branches.</summary>
    public static string Block(string choice, string? fallback)
    {
        return "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice Requires=\"a14\">" + choice + "</mc:Choice>" + (fallback is null ? string.Empty : "<mc:Fallback>" + fallback + "</mc:Fallback>") + "</mc:AlternateContent>";
    }

    /// <summary>Loads a deck whose slide has the shapes.</summary>
    public static Presentation Load(string shapes, out RecordingDiagnosticsSink sink)
    {
        return Load(AreaDecks.BuildSlide(shapes), out sink);
    }

    /// <summary>Loads a package.</summary>
    public static Presentation Load(byte[] package, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        return Presentation.Load(new MemoryStream(package, writable: false), new PowerSharp.LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
    }

    /// <summary>Saves a presentation.</summary>
    public static byte[] Save(Presentation presentation, PowerSharp.SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, options);
        return output.ToArray();
    }

    /// <summary>Gives the text of a part.</summary>
    public static string PartText(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Gives the shape tree of the first slide of a package.</summary>
    public static XElement Tree(byte[] package)
    {
        return XDocument.Parse(PartText(package, "ppt/slides/slide1.xml"), LinqLoadOptions.PreserveWhitespace).Descendants(XName.Get("spTree", P)).Single();
    }

    /// <summary>Gives the equations of a presentation, in document order.</summary>
    public static MathItem[] Items(Presentation presentation)
    {
        return [.. presentation.Slides[0].Shapes.Descendants().SelectMany(static shape => shape switch
        {
            Table table => table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody),
            AutoShape auto => [auto.TextBody],
            _ => [],
        }).OfType<TextBody>().SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items).OfType<MathItem>()];
    }

    /// <summary>Gives the blocks of the first slide, in document order.</summary>
    public static XElement[] Blocks(byte[] package)
    {
        return [.. Tree(package).Descendants(XName.Get("AlternateContent", Mc))];
    }

    /// <summary>Gives the first shape in the fallback of a block.</summary>
    public static XElement Fallback(XElement block)
    {
        return block.Element(XName.Get("Fallback", Mc))!.Elements().Single();
    }

    /// <summary>Changes the numerator of the first fraction of an equation.</summary>
    public static void Edit(MathItem item)
    {
        ((MathRun)((MathFraction)((MathZone)item.Content).Nodes[0]).Numerator.Nodes.Single()).Text = "c";
    }

    /// <summary>Compares two elements without the places of their namespace declarations.</summary>
    public static void AssertSame(XElement expected, XElement actual, string? message = null)
    {
        Assert.AreEqual(Normalize(expected), Normalize(actual), message);
    }

    /// <summary>Gives the XML of an element with every declaration left to the writer.</summary>
    public static string Normalize(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return copy.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    /// <summary>Parses markup with the prefixes of the slide and of math.</summary>
    public static XElement Parse(string xml)
    {
        return XElement.Parse(
            "<w xmlns:p=\"" + P + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:mc=\"" + Mc + "\"" + OmmlReadHarness.Declarations + ">" + xml + "</w>",
            LinqLoadOptions.PreserveWhitespace).Elements().Single();
    }

    /// <summary>Gets a name in DrawingML.</summary>
    public static XName A(string name)
    {
        return s_a + name;
    }
}
