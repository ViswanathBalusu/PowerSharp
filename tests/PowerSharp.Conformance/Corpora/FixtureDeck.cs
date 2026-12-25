// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Corpora;

/// <summary>
/// Builds the decks of the feature corpora: the minimal deck of the test utilities, whose slides hold markup that is written by hand from the schemas. Nothing of the library takes part, and each build gives
/// the same bytes.
/// </summary>
internal sealed class FixtureDeck
{
    public const string OfficeRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>The relationship of every slide to a PNG picture.</summary>
    public const string Picture = "rIdPicture";

    private const string Namespaces = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\""
        + " xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

    // One pixel.
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly OpcBuilder _builder = MinimalPptx.CreateBuilder();

    private readonly StringBuilder _slideList = new();

    private int _slides;

    private bool _hasPicture;

    public static byte[] Png => [.. s_png];

    /// <summary>Adds a slide.</summary>
    /// <param name="shapes">What is in the shape tree behind its properties.</param>
    /// <param name="background">The <c>p:bg</c>, or nothing.</param>
    /// <param name="afterTree">What follows the shape tree in the common data, or nothing.</param>
    /// <param name="timing">What follows the color mapping, or nothing.</param>
    /// <param name="rootAttributes">Further attributes of <c>p:sld</c>, or nothing.</param>
    /// <returns>The part, for further relationships.</returns>
    public OpcPart Slide(string shapes, string background = "", string afterTree = "", string timing = "", string rootAttributes = "")
    {
        _slides++;
        string xml = "<p:sld " + Namespaces + rootAttributes + "><p:cSld>" + background + "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + shapes + "</p:spTree>"
            + afterTree + "</p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>" + timing + "</p:sld>";
        string name = "/ppt/slides/slide" + Text(_slides) + ".xml";
        var part = new OpcPart(name, SlideContentType, xml);
        part.AddRelationship(OfficeRelationship + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rIdLayout");
        if (_slides == 1)
        {
            _builder.Parts[_builder.Parts.IndexOf(Part(name))] = part;
        }
        else
        {
            _builder.AddPart(part);
            string id = "rIdSlide" + Text(_slides);
            Part(MinimalPptx.PresentationPartName).AddRelationship(OfficeRelationship + "slide", "slides/slide" + Text(_slides) + ".xml", id: id);
            _slideList.Append("<p:sldId id=\"").Append(Text(255 + _slides)).Append("\" r:id=\"").Append(id).Append("\"/>");
        }

        if (xml.Contains("\"" + Picture + "\"", StringComparison.Ordinal))
        {
            part.AddRelationship(OfficeRelationship + "image", "../media/image1.png", id: Picture);
            _hasPicture = true;
        }

        return part;
    }

    /// <summary>Adds a part and a relationship from a slide to it.</summary>
    public FixtureDeck Attach(OpcPart slide, string id, string relationshipType, string name, string contentType, byte[] content)
    {
        slide.AddRelationship(relationshipType, name, id: id);
        _builder.AddPart(name, contentType, content);
        return this;
    }

    /// <summary>Adds a part.</summary>
    public FixtureDeck Add(string name, string contentType, byte[] content)
    {
        _builder.AddPart(name, contentType, content);
        return this;
    }

    /// <summary>Replaces text in a part of the minimal deck.</summary>
    public FixtureDeck Replace(string part, string old, string replacement)
    {
        OpcPart before = Part(part);
        Assert.Contains(old, before.Xml!, part);
        var after = new OpcPart(part, before.ContentType, before.Xml!.Replace(old, replacement, StringComparison.Ordinal));
        foreach (OpcRelationship relationship in before.Relationships)
        {
            after.Relationships.Add(relationship);
        }

        _builder.Parts[_builder.Parts.IndexOf(before)] = after;
        return this;
    }

    public OpcPart Part(string name)
    {
        return _builder.Parts.Single(part => part.PartName == name);
    }

    public byte[] Build()
    {
        Replace(MinimalPptx.PresentationPartName, "</p:sldIdLst>", _slideList + "</p:sldIdLst>");
        Replace(MinimalPptx.ExtendedPropertiesPartName, "<Slides>1</Slides>", "<Slides>" + Text(_slides) + "</Slides>");
        if (_hasPicture)
        {
            _builder.AddPart("/ppt/media/image1.png", "image/png", s_png);
        }

        return _builder.Build();
    }

    /// <summary>A rectangle.</summary>
    /// <param name="id">Its ID.</param>
    /// <param name="format">What follows the geometry in the shape properties.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="text">The text body, or nothing.</param>
    /// <param name="properties">The attributes of <c>p:spPr</c>.</param>
    public static string Shape(int id, string format = "", string geometry = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", string text = "", string properties = "")
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + Text(id) + "\" name=\"Shape " + Text(id) + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr" + properties + ">" + Transform(id) + geometry + format + "</p:spPr>" + text + "</p:sp>";
    }

    /// <summary>A place on the slide that depends on the ID, so that the shapes of a deck can be told apart when it is opened.</summary>
    public static string Transform(int id)
    {
        int column = id % 12;
        int row = id / 12 % 7;
        return "<a:xfrm><a:off x=\"" + Text(100_000 + (column * 1_000_000)) + "\" y=\"" + Text(100_000 + (row * 950_000)) + "\"/><a:ext cx=\"900000\" cy=\"850000\"/></a:xfrm>";
    }

    public static string Text(long number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }
}
