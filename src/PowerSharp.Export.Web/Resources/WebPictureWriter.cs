// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Web.Html;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Rendering;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web;

/// <summary>A picture of a slide as a file for pages.</summary>
/// <param name="Resource">The file.</param>
/// <param name="Width">The width on the slide in CSS pixels.</param>
/// <param name="Height">The height on the slide in CSS pixels.</param>
internal readonly record struct WebPicture(WebResource Resource, int Width, int Height);

/// <summary>
/// Makes the pictures of the semantic layer and the posters of media (T30.09.02, FR-WEB-120 to FR-WEB-122) with the encoder of the SVG export: cut to what the slide
/// shows, with no more pixels than the options ask for, as PNG or JPEG. A vector picture is drawn again by the SVG writer and never copied.
/// </summary>
internal sealed class WebPictureWriter
{
    private readonly HtmlExportSession _session;
    private readonly SvgImageEncoder _encoder;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public WebPictureWriter(HtmlExportSession session)
    {
        _session = session;
        _encoder = new SvgImageEncoder(
            session.Svg.Session.ImageMaterializer,
            id => session.Presentation.Images.Find(id)?.ReadAllBytes(),
            session.Options.Images.SufficientResolution,
            session.Options.Images.JpegQuality);
    }

    /// <summary>Gets the picture that a shape is.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="reference">Its ref.</param>
    /// <param name="kind">What the file is for: <see cref="WebResourceKind.Picture"/> or <see cref="WebResourceKind.Poster"/>.</param>
    /// <param name="ct">Cancels the encoding.</param>
    /// <returns>The picture, or <see langword="null"/> when the shape is a drawing or its picture cannot be read.</returns>
    public WebPicture? Get(RenderedSlide slide, Shape shape, string reference, WebResourceKind kind, CancellationToken ct)
    {
        if (_session.GetPictures(slide).Find(reference) is not { } drawn
            || !ElementRef.TryOf(shape, out ElementRef? source)
            || drawn.Image.Effects.Any(static effect => effect is BlurImageEffect or FillOverlayImageEffect))
        {
            return null;
        }

        Matrix3x2 m = drawn.Transform;
        double width = Math.Sqrt(((double)m.M11 * m.M11) + ((double)m.M12 * m.M12));
        double height = Math.Sqrt(((double)m.M21 * m.M21) + ((double)m.M22 * m.M22));
        if (!(width > 0d) || !(height > 0d))
        {
            return null;
        }

        if (drawn.Image.IsVector)
        {
            return DrawVector(slide, shape, source, kind, ct);
        }

        SvgImagePlacement placed = SvgCropPolicy.Resolve(drawn.Image, drawn.SourceRect, m, deleteCroppedAreas: true);
        return _encoder.Encode(placed.Image, new SvgImageUse(1, width, height), ct) is { } encoded
            ? new WebPicture(_session.Registry.Register(kind, encoded.MediaType, encoded.Bytes, shape.Name, source), Pixels(width), Pixels(height))
            : null;
    }

    /// <summary>Writes the <c>img</c> element of a picture, unless the resource policy leaves it out.</summary>
    /// <returns>Whether it was written.</returns>
    public bool TryWrite(HtmlWriter writer, RenderedSlide slide, WebPicture picture, string alternateText, bool isUnseen, CancellationToken ct)
    {
        if (_session.Policy.Resolve(picture.Resource, embed: false, HtmlExportSession.PagePath, CspDirective.Image, ct) is not { } url
            // A data URI of a layer that nobody sees would only be a second copy of the bytes, which the slide has already.
            || (isUnseen && url.StartsWith("data:", StringComparison.Ordinal)))
        {
            return false;
        }

        _ = writer.StartElement("img");
        ResourcePolicyEvaluator.WriteUrl(writer, "src", url);
        _ = writer.Attribute("alt", alternateText)
            .Attribute("width", picture.Width.ToString(CultureInfo.InvariantCulture))
            .Attribute("height", picture.Height.ToString(CultureInfo.InvariantCulture))
            .Attribute("decoding", "async");
        if (slide.Entry.PageIndex > 0)
        {
            _ = writer.Attribute("loading", "lazy");
        }

        _ = writer.EndElement();
        return true;
    }

    private WebPicture DrawVector(RenderedSlide slide, Shape shape, ElementRef source, WebResourceKind kind, CancellationToken ct)
    {
        ScenePage page = _session.Svg.Session.BuildShapePage(source, new ShapePageOptions(), ct);
        using var document = new MemoryStream();
        _ = _session.Svg.WritePage(page, document, shape.Name, slide.Entry.Slide.Number, declaration: true, ct);
        WebResource resource = _session.Registry.Register(kind, "image/svg+xml", document.ToArray(), shape.Name, source);
        return new WebPicture(resource, Pixels(page.DisplayList.PageSize.Width), Pixels(page.DisplayList.PageSize.Height));
    }

    private static int Pixels(double points)
    {
        return Math.Max(1, (int)Math.Round(points * 96d / 72d, MidpointRounding.AwayFromZero));
    }
}
