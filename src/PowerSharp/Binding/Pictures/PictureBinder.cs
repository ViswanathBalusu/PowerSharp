// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using PowerSharp.Binding.Expressions;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;

namespace PowerSharp.Binding;

/// <summary>
/// Gives pictures and picture placeholders an image from the data (FR-ENH-044): a data URI, or a reference that <see cref="IBindingImageResolver"/> knows. Nothing else is opened.
/// </summary>
internal static class PictureBinder
{
    /// <summary>The most bytes of one image, as for the data URIs of the picture operations.</summary>
    internal const int MaxImageBytes = 32 * 1024 * 1024;

    /// <summary>The most bytes of one SVG image.</summary>
    internal const int MaxSvgBytes = 8 * 1024 * 1024;

    private const string DataScheme = "data:";

    /// <summary>Binds a picture.</summary>
    /// <param name="shape">A picture or a picture placeholder.</param>
    /// <param name="markers">The markers of the shape.</param>
    /// <param name="marker">The marker with the path.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <returns>What became of the marker, or <see langword="null"/> when the shape is gone or its markers are already removed.</returns>
    public static BindingOutcome? Bind(Shape shape, BindingMarkers markers, BindingMarker marker, BindingScope scope, BindingSession session)
    {
        BindingValue value = PathResolver.Resolve(marker.Path, scope);
        string path = marker.Path.ToString();
        if (!value.IsResolved)
        {
            return session.Missing(path) == BindingOutcome.Kept ? BindingOutcome.Kept : Clear(shape, session);
        }

        if (value.Kind == BindingValueKind.Json && value.Element.ValueKind == JsonValueKind.Null)
        {
            return Clear(shape, session);
        }

        if (value.Kind != BindingValueKind.Json || value.Element.ValueKind != JsonValueKind.String)
        {
            session.Fail("The value of the path '" + path + "' is not an image.", ["a data URI", "a reference that the caller resolves"], BindingSession.Describe(value));
            return BindingOutcome.Empty;
        }

        if (session.GetString(value.Element, marker.Path) is not { } reference)
        {
            return BindingOutcome.Empty;
        }

        ReadOnlyMemory<byte> bytes;
        if (reference.StartsWith(DataScheme, StringComparison.OrdinalIgnoreCase))
        {
            if (Decode(reference, path, session) is not { } decoded)
            {
                return BindingOutcome.Empty;
            }

            bytes = decoded;
        }
        else if (session.Options.ImageResolver?.Resolve(reference) is { } resolved)
        {
            bytes = resolved;
        }
        else
        {
            string message = "The image of the path '" + path + "' is a reference that nothing resolves. Give a data URI, or set BindOptions.ImageResolver.";
            return session.Missing(path, message: message) == BindingOutcome.Kept ? BindingOutcome.Kept : Clear(shape, session);
        }

        if (Add(shape.Presentation!, bytes, path, session) is not { } image)
        {
            return BindingOutcome.Empty;
        }

        ReplaceImageFit fit = (marker.Fit ?? session.Options.PictureFit) switch
        {
            BindingPictureFit.Cover => ReplaceImageFit.Cover,
            BindingPictureFit.Stretch => ReplaceImageFit.Stretch,
            _ => ReplaceImageFit.Contain,
        };
        session.Touch(shape);
        if (shape is PictureFrame picture)
        {
            picture.ReplaceImage(image, new ReplaceImageOptions { Fit = fit });
            return BindingOutcome.Bound;
        }

        markers.Remove(keepValue: false, session);
        ClearText((AutoShape)shape);
        PictureFrame inserted = shape.ParentCollection!.InsertPicture(shape, image);
        if (fit != ReplaceImageFit.Cover)
        {
            // Inserting crops the image to fill the frame of the placeholder.
            inserted.ReplaceImage(image, new ReplaceImageOptions { Fit = fit });
        }

        session.Replace(shape, inserted);
        return null;
    }

    // A picture without an image is not shown. A placeholder without one only shows its prompt while the deck is edited, so it stays.
    private static BindingOutcome? Clear(Shape shape, BindingSession session)
    {
        if (shape is not PictureFrame)
        {
            return BindingOutcome.Empty;
        }

        session.Remove(shape);
        return null;
    }

    private static void ClearText(AutoShape placeholder)
    {
        if (placeholder.TextBody is not null && !placeholder.IsPromptTextPlaceholder)
        {
            placeholder.TextBody.SetText(string.Empty);
        }
    }

    private static byte[]? Decode(string uri, string path, BindingSession session)
    {
        int comma = uri.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0 || !uri.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || !uri.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
        {
            session.Fail("The data URI of the path '" + path + "' cannot be used.", ["data:image/png;base64,<data>"], "another form of data URI");
            return null;
        }

        ReadOnlySpan<char> text = uri.AsSpan(comma + 1);
        if (text.Length / 4L * 3 > MaxImageBytes + 3L)
        {
            TooLarge(path, session);
            return null;
        }

        byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64Chars(text, buffer, out int written) || written == 0)
        {
            session.Fail("The data URI of the path '" + path + "' is not valid base64.", ["data:image/png;base64,<data>"], "text that is not base64");
            return null;
        }

        return buffer[..written];
    }

    private static ImageReference? Add(Presentation presentation, ReadOnlyMemory<byte> bytes, string path, BindingSession session)
    {
        ImageFormat? format = ImageSniffer.DetectFormat(bytes.Span);
        if (bytes.Length > (format == ImageFormat.Svg ? MaxSvgBytes : MaxImageBytes))
        {
            TooLarge(path, session);
            return null;
        }

        try
        {
            if (format == ImageFormat.Svg)
            {
                return presentation.Images.AddSvg(SvgImage.FromBytes(bytes), new AddSvgOptions(Service: session.Options.Layout.Images)).Svg.Reference;
            }

            // The size is checked before anything decodes the image.
            if (format is ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Gif && ImageSniffer.TryIdentify(bytes.Span, out ImageInfo? info))
            {
                ResourceLimits limits = session.Options.Limits.Resources;
                if (info.PixelWidth > limits.MaxImageDimension || info.PixelHeight > limits.MaxImageDimension || (long)info.PixelWidth * info.PixelHeight > limits.MaxImagePixels)
                {
                    session.Fail("The image of the path '" + path + "' has too many pixels.", ["a smaller image"], "more pixels than the limits allow");
                    return null;
                }

                return presentation.Images.Add(bytes, new AddImageOptions { Transcoder = session.Options.Layout.ImageTranscoder }).Reference;
            }
        }
        catch (PowerSharpException)
        {
            // Not an SVG document, or more than its limits allow: reported as what the sniffer does not know.
        }

        session.Fail("The data of the path '" + path + "' is not an image that can be used.", ["PNG", "JPEG", "GIF", "SVG"], "other data");
        return null;
    }

    private static void TooLarge(string path, BindingSession session)
    {
        session.Fail("The image of the path '" + path + "' is too large.", ["at most 32 MiB, and 8 MiB for SVG"], "more");
    }
}
