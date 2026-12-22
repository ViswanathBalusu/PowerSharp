// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.RichText.Effective;

namespace PowerSharp.Tests.RichText;

/// <summary>Text bodies for the tests of the editing APIs (S11.10): read from the XML of paragraphs, and compared by the XML they are written as.</summary>
internal static class EditFixture
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Frame = "<a:bodyPr/><a:lstStyle/>";

    /// <summary>Reads a body from its paragraphs.</summary>
    public static TextBody Read(string paragraphs)
    {
        return TextBodyXml.Read(Frame + paragraphs);
    }

    /// <summary>Writes the paragraphs of a body.</summary>
    public static string Write(TextBody body)
    {
        string xml = TextBodyXml.Write(body);
        int start = xml.IndexOf("<a:p>", StringComparison.Ordinal);
        int empty = xml.IndexOf("<a:p/>", StringComparison.Ordinal);
        start = start < 0 ? empty : empty < 0 ? start : Math.Min(start, empty);
        int end = Math.Max(xml.LastIndexOf("</a:p>", StringComparison.Ordinal), xml.LastIndexOf("<a:p/>", StringComparison.Ordinal)) + "</a:p>".Length;
        return xml[start..end];
    }

    /// <summary>A run with the attributes of its properties.</summary>
    public static string R(string text, string attributes = "")
    {
        return "<a:r>" + (attributes.Length == 0 ? string.Empty : "<a:rPr " + attributes + "/>") + (text.Length == 0 ? "<a:t/>" : "<a:t>" + text + "</a:t>") + "</a:r>";
    }

    /// <summary>A paragraph.</summary>
    public static string P(params string[] content)
    {
        string all = string.Concat(content);
        return all.Length == 0 ? "<a:p/>" : "<a:p>" + all + "</a:p>";
    }

    /// <summary>Loads a deck whose first slide has one shape with the given text.</summary>
    public static Presentation LoadDeck(string paragraphs, string bodyProperties = "<a:bodyPr/>")
    {
        return PageRoundTrip.Load(AreaDecks.BuildSlide(
            "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody>" + bodyProperties + "<a:lstStyle/>" + paragraphs + "</p:txBody></p:sp>"));
    }

    /// <summary>The text of the shape of <see cref="LoadDeck"/>.</summary>
    public static TextBody BodyOf(Presentation deck)
    {
        return ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!;
    }

    public static Presentation SaveAndLoad(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return PageRoundTrip.Load(output.ToArray());
    }

    /// <summary>The paragraphs as they stand in the file of a loaded deck.</summary>
    public static XElement[] Paragraphs(Presentation deck)
    {
        // A saved shape with an equation has a second branch for programs that do not read equations (SR-MTH-005); its paragraphs are not those of the model.
        return [.. PageRoundTrip.ReadSource(deck.Slides[0]).Descendants(XName.Get("p", A)).Where(static p => !p.Ancestors().Any(static e => e.Name.LocalName == "Fallback"))];
    }

    /// <summary>The text of a run, a break or a field with its links, as <c>text{click|hover}</c>.</summary>
    public static string Links(TextBody body)
    {
        return string.Join('\n', body.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.Select(static item =>
        {
            RunProperties? properties = RunSplitter.PropertiesOf(item);
            string links = properties?.ClickHyperlink?.Tooltip + "|" + properties?.HoverHyperlink?.Tooltip;
            string text = item switch
            {
                Run run => run.Text,
                LineBreak => "/",
                TextField field => "#" + field.CachedText,
                _ => "?",
            };
            return text + (links == "|" ? "." : "{" + links + "}");
        }))));
    }

    public static Hyperlink Link(string name)
    {
        return Hyperlink.ToUrl("https://example.com/" + name) with { Tooltip = name };
    }
}
