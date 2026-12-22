// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>Decks with one picture on the first slide that has media elements.</summary>
internal static class MediaDecks
{
    public const string Video = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video";
    public const string Audio = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio";
    public const string Media = "http://schemas.microsoft.com/office/2007/relationships/media";
    public const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    public static byte[] Film { get; } = [1, 2, 3, 4, 5];

    /// <summary>Gives the extension with <c>p14:media</c>.</summary>
    public static string Office(string attributes, string content = "")
    {
        return $"<p:extLst><p:ext uri=\"{{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}}\"><p14:media xmlns:p14=\"{P14}\" {attributes}>{content}</p14:media></p:ext></p:extLst>";
    }

    public static byte[] Deck(string media, string relationships, params (string Name, string ContentType, byte[] Content)[] parts)
    {
        string picture = $"<p:pic {ObjectDecks.Declarations}><p:nvPicPr><p:cNvPr id=\"77\" name=\"Film\" descr=\"A film\"><a:hlinkClick r:id=\"\" action=\"ppaction://media\"/></p:cNvPr><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr>"
            + $"<p:nvPr>{media}</p:nvPr></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdPoster\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
        return ObjectDecks.WithShapes(
            ObjectDecks.Plain(out _, out _),
            picture,
            ObjectDecks.Relationship("rIdPoster", ObjectDecks.ImageType, "../media/poster9.png") + relationships,
            [("ppt/media/poster9.png", "image/png", ObjectDecks.Png), .. parts]);
    }

    /// <summary>Gives a deck with an embedded film, as PowerPoint 2010 wrote it: both relationships lead to the part.</summary>
    public static byte[] Embedded(string content = "")
    {
        return Deck(
            "<a:videoFile r:link=\"rIdV\"/>" + Office("r:embed=\"rIdM\"", content),
            ObjectDecks.Relationship("rIdV", Video, "../media/film9.mp4") + ObjectDecks.Relationship("rIdM", Media, "../media/film9.mp4"),
            ("ppt/media/film9.mp4", "video/mp4", Film));
    }

    public static MediaFrame Frame(Presentation presentation)
    {
        return (MediaFrame)presentation.Slides[0].Shapes.Shapes.Single(static shape => shape is MediaFrame);
    }

    public static byte[] Bytes(MediaFrame frame)
    {
        using Stream data = frame.Source.EmbeddedAsset!.OpenRead();
        using var copy = new MemoryStream();
        data.CopyTo(copy);
        return copy.ToArray();
    }

    public static MediaFrame Read(byte[] package, out string[] codes)
    {
        var sink = new CollectingDiagnosticsSink();
        MediaFrame frame = Frame(ObjectDecks.Load(package, sink));
        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Order(StringComparer.Ordinal)];
        return frame;
    }
}
