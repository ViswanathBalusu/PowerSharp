// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary>A source that was checked: an image of the presentation, or bytes that are added when the operation is applied.</summary>
internal sealed record ImageSource(PresentationImage? Existing, byte[]? Bytes, SvgImage? Svg, byte[]? Fallback, string? Path);

/// <summary>
/// Turns an <see cref="ImageSourceSpecJson"/> into bytes and checks them (FR-IMG-668). Nothing is added to the presentation before the operation is applied, and the resolver of the caller
/// is asked once.
/// </summary>
internal static class ImageSourceResolver
{
    public const int MaxDataUriBytes = 32 * 1024 * 1024;
    public const int MaxSvgBytes = 8 * 1024 * 1024;

    private static readonly ConditionalWeakTable<ImageSourceSpecJson, ImageSource> s_resolved = [];

    public static ImageSource Take(ImageSourceSpecJson spec)
    {
        return s_resolved.TryGetValue(spec, out ImageSource? source) ? source : throw new InvalidOperationException("The source was not resolved by the validator.");
    }

    /// <summary>Adds the image of a checked source to the presentation; bytes that it already holds give the image it has.</summary>
    public static PresentationImage Add(ApplyContext context, ImageSource source)
    {
        ImageCollection images = context.Presentation.Images;
        if (source.Existing is { } existing)
        {
            return existing;
        }

        if (source.Svg is { } svg)
        {
            return images.AddSvg(svg, new AddSvgOptions(Fallback: source.Fallback, Service: context.IsDryRun ? null : context.Layout.Images)).Svg;
        }

        return images.Add(source.Bytes!, new AddImageOptions { Transcoder = context.IsDryRun ? null : context.Layout.ImageTranscoder });
    }

    public static ImageSource? Resolve(ValidationContext context, ImageSourceSpecJson? spec, string pointer, string? fallback = null)
    {
        int given = spec is null ? 0 : new[] { spec.Image, spec.DataUri, spec.Path, spec.Svg }.Count(static member => member is not null);
        if (spec is null || given != 1)
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, pointer, "A source has exactly one of image, dataUri, path and svg.", expected: ["image", "dataUri", "path", "svg"]);
            return null;
        }

        ImageSource? source = spec switch
        {
            { Image: { } reference } => FromImage(context, reference, pointer + "/image"),
            { DataUri: { } data } => DecodeDataUri(context, data, pointer + "/dataUri") is { } bytes ? Check(context, bytes, pointer + "/dataUri", null) : null,
            { Svg: { } text } => FromSvg(context, text, pointer + "/svg"),
            _ => FromPath(context, spec.Path!, pointer + "/path"),
        };
        if (source is null)
        {
            return null;
        }

        if (fallback is not null)
        {
            if (source.Svg is null)
            {
                PictureErrors.Report(context, PictureErrors.Conflicting, "/svgFallback", "svgFallback goes with an SVG source.");
                return null;
            }

            byte[]? raster = DecodeDataUri(context, fallback, "/svgFallback");
            if (raster is null || Check(context, raster, "/svgFallback", null) is not { } checkedRaster)
            {
                return null;
            }

            if (checkedRaster.Svg is not null)
            {
                PictureErrors.Report(context, PictureErrors.Undecodable, "/svgFallback", "The fallback of an SVG image is a raster image.");
                return null;
            }

            source = source with { Fallback = raster };
        }

        s_resolved.AddOrUpdate(spec, source);
        return source;
    }

    private static ImageSource? FromImage(ValidationContext context, string reference, string pointer)
    {
        PresentationImage? image = context.Presentation.Images.Find(reference);
        if (image is null)
        {
            PictureErrors.Report(context, PictureErrors.UnknownImage, pointer, "The presentation has no image, or more than one, with these digits.", found: reference);
            return null;
        }

        return new ImageSource(image, null, null, null, null);
    }

    private static byte[]? DecodeDataUri(ValidationContext context, string data, string pointer)
    {
        int comma = data.IndexOf(',', StringComparison.Ordinal);
        if (!data.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || comma < 0 || !data.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
        {
            PictureErrors.Report(context, PictureErrors.MalformedDataUri, pointer, "Give data:image/<type>;base64,<data>.");
            return null;
        }

        ReadOnlySpan<char> text = data.AsSpan(comma + 1);
        if (text.Length / 4L * 3 > MaxDataUriBytes + 3L)
        {
            PictureErrors.Report(context, PictureErrors.TooLarge, pointer, "A data URI holds at most 32 MiB.");
            return null;
        }

        byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64Chars(text, buffer, out int written) || written == 0)
        {
            PictureErrors.Report(context, PictureErrors.MalformedDataUri, pointer, "The data is not base64.");
            return null;
        }

        if (written > MaxDataUriBytes)
        {
            PictureErrors.Report(context, PictureErrors.TooLarge, pointer, "A data URI holds at most 32 MiB.");
            return null;
        }

        return buffer.AsSpan(0, written).ToArray();
    }

    private static ImageSource? FromSvg(ValidationContext context, string text, string pointer)
    {
        if (text.Length > MaxSvgBytes || Encoding.UTF8.GetByteCount(text) > MaxSvgBytes)
        {
            PictureErrors.Report(context, PictureErrors.TooLarge, pointer, "SVG text holds at most 8 MiB.");
            return null;
        }

        return Check(context, Encoding.UTF8.GetBytes(text), pointer, null);
    }

    private static ImageSource? FromPath(ValidationContext context, string path, string pointer)
    {
        if (context.Resources is not { } resolver)
        {
            PictureErrors.Report(context, PictureErrors.Unresolved, pointer, "No resolver reads paths; the caller sets ApplyOptions.Resources.");
            return null;
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)));
        using var cache = new ResourceCache();
        var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = resolver }, scope, context.Presentation.Blobs, cache);
        ResourceOutcome outcome;
        try
        {
            outcome = service.ResolveAsync(new ResourceReference(ResourceKind.Image, ResourcePurpose.Embed, path)).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException)
        {
            PictureErrors.Report(context, PictureErrors.Unresolved, pointer, "The path cannot be read.");
            return null;
        }

        if (!outcome.IsResolved)
        {
            PictureErrors.Report(context, PictureErrors.Unresolved, pointer, "The resolver did not give the content (" + outcome.Status + ").");
            return null;
        }

        using Stream content = context.Presentation.Blobs.Get(outcome.Blob!.Value).OpenRead();
        if (content.Length > ResourceLimits.Server.MaxInputBytes)
        {
            PictureErrors.Report(context, PictureErrors.TooLarge, pointer);
            return null;
        }

        byte[] bytes = new byte[content.Length];
        content.ReadExactly(bytes);
        return Check(context, bytes, pointer, path);
    }

    // The header (PSA1401) and the pixel limits (PSA1403), before anything decodes or stores the bytes.
    private static ImageSource? Check(ValidationContext context, byte[] bytes, string pointer, string? path)
    {
        if (ImageSniffer.DetectFormat(bytes) == ImageFormat.Svg)
        {
            if (bytes.Length > MaxSvgBytes)
            {
                PictureErrors.Report(context, PictureErrors.TooLarge, pointer, "SVG holds at most 8 MiB.");
                return null;
            }

            try
            {
                return new ImageSource(null, bytes, SvgImage.FromBytes(bytes), null, path);
            }
            catch (PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException)
            {
                PictureErrors.Report(context, PictureErrors.TooLarge, pointer);
                return null;
            }
            catch (PowerSharp.Primitives.Diagnostics.PowerSharpException)
            {
                PictureErrors.Report(context, PictureErrors.Undecodable, pointer, "The text is not an SVG document.");
                return null;
            }
        }

        if (!ImageSniffer.TryIdentify(bytes, out ImageInfo? info))
        {
            PictureErrors.Report(context, PictureErrors.Undecodable, pointer);
            return null;
        }

        ResourceLimits limits = ResourceLimits.Server;
        if (info.PixelWidth > limits.MaxImageDimension || info.PixelHeight > limits.MaxImageDimension || (long)info.PixelWidth * info.PixelHeight > limits.MaxImagePixels)
        {
            PictureErrors.Report(context, PictureErrors.TooLarge, pointer, "The image has too many pixels.");
            return null;
        }

        return new ImageSource(null, bytes, null, null, path);
    }
}
