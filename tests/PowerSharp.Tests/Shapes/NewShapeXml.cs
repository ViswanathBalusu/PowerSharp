// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Shapes;

/// <summary>Writes the shapes of a page with the writers of the PPTX format, the way the mapper of a slide does, for the tests of new shapes (T09.08.01 to T09.08.04).</summary>
internal static class NewShapeXml
{
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";

    private const string SlidePart = "/ppt/slides/slide1.xml";

    /// <summary>Writes the tree as a slide part, <c>p:sld/p:cSld/p:spTree</c>, and requires that the writers report nothing.</summary>
    public static string WritePart(ShapeTree tree)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var seams = new ShapeTreeWriteSeams();
        new ShapeFormatWriter(null).Register(seams);
        ShapeStyleMapper.Register(seams);
        _ = seams.RegisterChild(ShapeElementKind.Sp, "txBody", (services, shape) =>
        {
            if (shape is not AutoShape { TextBody: { } body })
            {
                return false;
            }

            TextBodyWriter.Write(services.Writer, scope, SlidePart, "p", body, NoHyperlinks.Instance, services.Emitter);
            return true;
        });
        var shapes = new ShapeTreeWriter(seams, new ShapeReadState { Geometries = new ShapeGeometryTable() });
        PagePartLayout layout = PagePartLayout.Empty;
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapes);
            shapes.Plan(session, tree);
            TextBody[] bodies = [.. tree.Descendants().OfType<AutoShape>().Select(static shape => shape.TextBody).OfType<TextBody>()];
            foreach (TextBody body in bodies)
            {
                TextBodyWriter.Plan(emitter, body);
            }

            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapes.RegisterNamespaces(namespaces, tree);
            foreach (TextBody body in bodies)
            {
                TextBodyWriter.RegisterNamespaces(namespaces, body);
            }

            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join(", ", sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)));
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Writes the tree and returns the elements of its top-level shapes, in order.</summary>
    public static XElement[] WriteShapes(ShapeTree tree)
    {
        return [.. XElement.Parse(WritePart(tree)).Descendants(XName.Get("spTree", P)).Single().Elements().Skip(2)];
    }

    /// <summary>Makes what a deck creates on first use, the comments of a page and the theme of a master, so that two dumps of the deck differ only in what an edit changed.</summary>
    public static ShapeDeck CreateDeckForDumps()
    {
        var deck = new ShapeDeck();
        _ = deck.Slide.Comments;
        _ = deck.Master.Theme;
        deck.Presentation.EditDiagnostics = null;
        return deck;
    }

    /// <summary>Compares the children of an element with expected markup, which may use the prefixes a, p and a16; namespace declarations do not count.</summary>
    public static void AssertContent(string expected, XElement actual, string message)
    {
        var root = XElement.Parse("<root xmlns:a=\"" + A + "\" xmlns:p=\"" + P + "\" xmlns:a16=\"" + A16 + "\">" + expected + "</root>");
        Assert.AreEqual(
            string.Concat(root.Elements().Select(Text)),
            string.Concat(actual.Elements().Select(Text)),
            message);
    }

    public static XElement Child(XElement element, string localName)
    {
        return element.Element(XName.Get(localName, P)) ?? throw new AssertFailedException("There is no p:" + localName + " in " + element);
    }

    private static string Text(XElement element)
    {
        string attributes = string.Concat(element.Attributes().Where(static a => !a.IsNamespaceDeclaration).Select(static a => " " + a.Name + "=\"" + a.Value + "\""));
        string content = element.HasElements ? string.Concat(element.Elements().Select(Text)) : element.Value;
        return "<" + element.Name + attributes + ">" + content + "</>\n";
    }

    private sealed class NoHyperlinks : IHyperlinkWriteHost
    {
        public static NoHyperlinks Instance { get; } = new();

        public string AddExternalRelationship(string target)
        {
            throw new AssertFailedException("A new shape has no hyperlink.");
        }

        public string? AddSlideRelationship(Slide slide)
        {
            throw new AssertFailedException("A new shape has no hyperlink.");
        }

        public uint? GetCustomShowId(CustomShow show)
        {
            throw new AssertFailedException("A new shape has no hyperlink.");
        }

        public string AddAudioRelationship(HyperlinkSound sound)
        {
            throw new AssertFailedException("A new shape has no hyperlink.");
        }
    }
}
