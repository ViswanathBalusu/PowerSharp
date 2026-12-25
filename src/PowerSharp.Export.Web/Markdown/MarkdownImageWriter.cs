// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web;

/// <summary>Decides the link of each picture and keeps the files that the document links to (FR-WEB-249, FR-WEB-250, SR-WEB-023).</summary>
/// <remarks>
/// The name of a file is made from its content only. A raster picture that every browser shows is saved as it is; its type is what its bytes are, not what the deck says.
/// Any other raster picture is saved as PNG. A vector picture is drawn again by the SVG writer and never copied, because an SVG file can hold scripts (FR-WEB-122).
/// </remarks>
internal sealed class MarkdownImageWriter(Presentation presentation, MarkdownExportOptions options, DiagnosticsReporter reporter, bool savesFiles, CancellationToken ct)
{
    private const string SvgType = "image/svg+xml";

    private readonly Dictionary<string, (string Hash, ReadOnlyMemory<byte> Data)> _files = new(StringComparer.Ordinal);
    private readonly List<string> _paths = [];

    // The pictures of the deck that are used without a change, with the name of their file: a picture can be on many slides.
    private readonly Dictionary<ImageReference, (string MediaType, ReadOnlyMemory<byte> Data, string Hash)> _read = [];

    /// <summary>Gets the pictures to write, in the order in which the document first names them. The paths are those of the output.</summary>
    public IEnumerable<(string Path, ReadOnlyMemory<byte> Data)> Files => _paths.Select(path => (path, _files[path].Data));

    /// <summary>Gets the picture of a frame.</summary>
    public MarkdownPicture GetPicture(PictureFrame frame)
    {
        string alt = HtmlExportSession.OneLine(string.IsNullOrWhiteSpace(frame.AltText) ? frame.Name : frame.AltText);
        Primitives.Geometry.Rect2D bounds = frame.GetSlideBounds();
        return new MarkdownPicture(alt, IsUsed ? GetLink(frame, alt) : null)
        {
            Title = HtmlExportSession.OneLine(frame.AltTextTitle),
            Width = Pixels(bounds.Width.ToPoints()),
            Height = Pixels(bounds.Height.ToPoints()),
        };
    }

    /// <summary>Gets the picture of a whole slide, or <see langword="null"/> when nothing could link to it: the heading says what its alternate text would.</summary>
    public MarkdownPicture? GetPicture(Slide slide)
    {
        if (!IsUsed)
        {
            return null;
        }

        ReadOnlyMemory<byte> data;
        string mediaType = SvgType;
        if (options.VisualImages is SlideImageFormat.BitmapImage bitmap)
        {
            using RenderedImage image = slide.RenderToImage(new RasterOptions { Dpi = 96f * bitmap.Scale, Format = bitmap.Format }, options.Rendering, ct);
            data = image.Encode();
            mediaType = bitmap.Format == RasterFormat.Jpeg ? "image/jpeg" : "image/png";
        }
        else
        {
            var svg = (SlideImageFormat.SvgImage)options.VisualImages;
            using var output = new MemoryStream();
            _ = slide.SaveAsSvg(output, svg.Options, ct);
            data = output.ToArray();
        }

        string alt = HtmlExportSession.OneLine(slide.GetTitle());
        alt = alt.Length == 0 ? string.Create(CultureInfo.InvariantCulture, $"Slide {slide.Number}") : alt;
        return new MarkdownPicture(alt, Link(ElementRef.Of(slide), mediaType, data, Hash(data), alt));
    }

    /// <summary>
    /// Writes a picture: <c>![alt](link "title")</c>, with its size in the syntax of the flavor, or its alternate text as a paragraph when it has no link.
    /// </summary>
    /// <returns>The block; empty when there is neither a link nor an alternate text.</returns>
    public static string Write(MarkdownPicture picture, MarkdownWriter writer, MarkdownFeatureSet features)
    {
        MarkdownEscaper escaper = writer.Escaper;
        string alt = writer.FormatText(picture.AltText ?? string.Empty);
        if (string.IsNullOrEmpty(picture.Link))
        {
            return escaper.EscapeLineStart(alt);
        }

        string? title = string.IsNullOrWhiteSpace(picture.Title) ? null : HtmlExportSession.OneLine(picture.Title);
        (int Width, int Height)? size = picture.Width is { } width && picture.Height is { } height ? (width, height) : null;
        if (size is { } pixels && features is { ImageSize: ImageSizeSyntax.Html, InlineHtml: true })
        {
            string source = MarkdownEscaper.EscapeAttribute(MarkdownInlineWriter.EncodeDestination(picture.Link, isAttribute: true));
            string description = MarkdownEscaper.EscapeAttribute(MarkdownWriter.FoldToLine(picture.AltText ?? string.Empty));
            string titled = title is null ? string.Empty : " title=\"" + MarkdownEscaper.EscapeAttribute(title) + "\"";
            return string.Create(CultureInfo.InvariantCulture, $"<img src=\"{source}\" alt=\"{description}\"{titled} width=\"{pixels.Width}\" height=\"{pixels.Height}\">");
        }

        string image = "![" + alt + "](" + MarkdownInlineWriter.EncodeDestination(picture.Link) + (title is null ? string.Empty : " " + escaper.QuoteTitle(title, isCell: false)) + ")";
        return size is not { } given ? image : features.ImageSize switch
        {
            ImageSizeSyntax.Pandoc => string.Create(CultureInfo.InvariantCulture, $"{image}{{width={given.Width}px height={given.Height}px}}"),
            ImageSizeSyntax.Kramdown => string.Create(CultureInfo.InvariantCulture, $"{image}{{: width=\"{given.Width}\" height=\"{given.Height}\"}}"),
            _ => image,
        };
    }

    // Without a file and without a callback there is nothing to link to, except for the importer, which reads data addresses.
    private bool IsUsed => savesFiles || options.ImageSaving is not null || IsRoundTrip;

    private bool IsRoundTrip => options.Profile == MarkdownProfile.PowerSharpRoundTrip;

    private string? GetLink(PictureFrame frame, string alt)
    {
        PresentationImage? vector = Find(frame.Fill.Blip.SvgImage);
        PresentationImage? image = vector ?? Find(frame.Image);
        if (image is null)
        {
            return null;
        }

        switch (image.Format)
        {
            case ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Gif or ImageFormat.Bmp or ImageFormat.WebP:
                if (!_read.TryGetValue(image.Reference, out (string MediaType, ReadOnlyMemory<byte> Data, string Hash) read))
                {
                    ReadOnlyMemory<byte> bytes = image.ReadAllBytes();
                    read = (ImageSniffer.GetContentType(image.Format), bytes, Hash(bytes));
                    _read.Add(image.Reference, read);
                }

                return Link(ElementRef.Of(frame), read.MediaType, read.Data, read.Hash, alt);
            case ImageFormat.Svg or ImageFormat.Emf or ImageFormat.Wmf:
                using (var output = new MemoryStream())
                {
                    _ = frame.SaveAsSvg(output, SvgExportOptions.Default with { Rendering = options.Rendering }, ct);
                    byte[] drawn = output.ToArray();
                    return Link(ElementRef.Of(frame), SvgType, drawn, Hash(drawn), alt);
                }

            case ImageFormat.Unknown:
                return null;
            default:
                using (RenderedImage rendered = frame.RenderToImage(render: options.Rendering, cancellationToken: ct))
                {
                    ReadOnlyMemory<byte> pixels = rendered.Encode();
                    return Link(ElementRef.Of(frame), "image/png", pixels, Hash(pixels), alt);
                }
        }
    }

    private PresentationImage? Find(ImageReference? reference)
    {
        return reference is { IsDefault: false } used ? presentation.Images.Find(used.Id) : null;
    }

    // The link of the callback, or that of a file.
    private string? Link(ElementRef source, string mediaType, ReadOnlyMemory<byte> data, string hash, string alt)
    {
        ct.ThrowIfCancellationRequested();
        string extension = mediaType switch
        {
            "image/png" => ".png",
            "image/jpeg" => ".jpg",
            "image/gif" => ".gif",
            "image/bmp" => ".bmp",
            "image/webp" => ".webp",
            _ => ".svg",
        };
        string folder = options.ImagesFolder.TrimEnd('/') + "/";
        string relative = folder + hash[..12] + extension;
        string directory = options.FileName[..(options.FileName.LastIndexOf('/') + 1)];

        // Two pictures can be made to have the same short name.
        if (_files.TryGetValue(directory + relative, out (string Hash, ReadOnlyMemory<byte> Data) other) && other.Hash != hash)
        {
            relative = folder + hash + extension;
        }

        if (options.ImageSaving?.Invoke(new MarkdownImageContext(source, mediaType, mediaType == SvgType, data, relative, alt)) is { } given)
        {
            return Html.UrlPolicy.Filter(given, Html.UrlUse.Resource, reporter);
        }

        if (!savesFiles && IsRoundTrip)
        {
            return "data:" + mediaType + ";base64," + Convert.ToBase64String(data.Span);
        }

        if (!savesFiles || Html.UrlPolicy.Filter(options.BaseUrl + string.Join('/', relative.Split('/').Select(Uri.EscapeDataString)), Html.UrlUse.Resource, reporter) is not { } link)
        {
            return null;
        }

        if (_files.TryAdd(directory + relative, (hash, data)))
        {
            _paths.Add(directory + relative);
        }

        return link;
    }

    private static string Hash(ReadOnlyMemory<byte> data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data.Span));
    }

    private static int? Pixels(double points)
    {
        double pixels = Math.Round(points * 96d / 72d, MidpointRounding.AwayFromZero);
        return pixels is >= 1d and <= int.MaxValue ? (int)pixels : null;
    }
}
