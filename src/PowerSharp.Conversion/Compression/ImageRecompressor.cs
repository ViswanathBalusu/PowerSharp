// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Conversion.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering;

namespace PowerSharp.Conversion;

/// <summary>
/// Makes the images of a presentation smaller (spec 34 section 6.4, FR-LOW-062 to FR-LOW-065): it plans every change first, so that a cancelled compression changes nothing, and then
/// applies them as one change.
/// </summary>
internal static class ImageRecompressor
{
    // An image keeps its pixels until it has more than 1.1 times what it needs.
    private const double Threshold = 1.1;

    /// <summary>Compresses the images.</summary>
    public static ImageCompressionReport Run(Presentation presentation, ImageCompressionOptions options, IDiagnosticsSink sink, CancellationToken ct)
    {
        IImageProcessingService service = RenderingLayoutServices.Default.Images!;
        long before = StructureCleanup.ImageBytes(presentation);
        var reporter = new DiagnosticsReporter(sink) { EmitTelemetry = false };
        var changes = new List<Change>();
        foreach (AnalyzedImage image in ImageUseAnalyzer.Analyze(presentation))
        {
            ct.ThrowIfCancellationRequested();
            if (Plan(image, options, service, out string reason, ct) is { } change)
            {
                changes.Add(change);
            }
            else
            {
                Report(reporter, image.Image, reason);
            }
        }

        Apply(presentation, changes, CompressionPlanner.GetState(options.TargetDpi));
        return new ImageCompressionReport([.. changes.Select(static change => change.Item)], before, StructureCleanup.ImageBytes(presentation));
    }

    private static Change? Plan(AnalyzedImage image, ImageCompressionOptions options, IImageProcessingService service, out string reason, CancellationToken ct)
    {
        PresentationImage source = image.Image;
        if (ReasonToKeep(image, options) is { } keep)
        {
            reason = keep;
            return null;
        }

        CropPlan? crop = options.DeleteCroppedAreas ? CropApplier.Plan(image) : null;
        ImageInfo info = source.Info;
        (int width, int height) = crop is null ? (info.PixelWidth, info.PixelHeight) : (crop.Region.Width, crop.Region.Height);

        // Unknown as soon as one use is.
        (long Width, long Height)? needed = (0, 0);
        for (int i = 0; i < image.Uses.Count; i++)
        {
            RelativeRect rect = crop is null ? ImageUseAnalyzer.CropOf(image.Uses[i]) : crop.SourceRects[i] ?? RelativeRect.None;
            needed = RequiredSize.Max(needed, ImageUseAnalyzer.NeededPixels(image.Uses[i], rect, options.TargetDpi));
        }

        (int Width, int Height)? target = needed is { } size ? RequiredSize.Target(width, height, size, Threshold) : null;
        bool convert = options.ConvertOpaquePngToJpeg && info.Format == ImageFormat.Png;
        if (crop is null && target is null && !convert)
        {
            reason = needed is null ? "the size in which it is shown is not known" : "it has no more pixels than it needs";
            return null;
        }

        try
        {
            ReadOnlyMemory<byte> data = Encode(source, crop?.Region, target, new RecodeOptions(options.JpegQuality), service, ct);
            bool converted = convert && ToJpeg(ref data, options.JpegQuality, ct);
            if (data.Length >= source.ByteLength)
            {
                reason = "the new image would not be smaller";
                return null;
            }

            reason = string.Empty;
            (int newWidth, int newHeight) = target ?? (width, height);
            return new Change(
                image,
                data,
                crop?.SourceRects,
                new ImageCompressionItem(
                    source, source.ByteLength, data.Length, info.PixelWidth, info.PixelHeight, newWidth, newHeight, target is not null, crop is not null, converted));
        }
        catch (PowerSharpException)
        {
            // Damaged, or above the limits of the decoder.
            reason = "it cannot be decoded";
            return null;
        }
    }

    // FR-LOW-065 and step 3, as far as no pixel has to be read.
    private static string? ReasonToKeep(AnalyzedImage image, ImageCompressionOptions options)
    {
        ImageInfo info = image.Image.Info;
        if (info.Format is ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Svg)
        {
            return "it is a vector image";
        }

        if (info.IsAnimated)
        {
            return "it is animated";
        }

        if (!CompressionPlanner.IsScalable(info))
        {
            return "its format or colors would be lost";
        }

        if (image.Uses.Any(static use => use.HasCompanion))
        {
            return "it is the fallback or the original of another image";
        }

        if (image.Image.ByteLength < options.MinBytes)
        {
            return "it is small";
        }

        return options.Scope is { } scope && !image.Uses.All(use => IsIn(scope, use.Usage.Node)) ? "it is used outside the slides to compress" : null;
    }

    private static bool IsIn(IReadOnlyList<Slide> scope, ModelNode node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is Slide slide)
            {
                return scope.Any(other => ReferenceEquals(other, slide));
            }
        }

        return false;
    }

    private static ReadOnlyMemory<byte> Encode(
        PresentationImage image, ImagePixelRect? region, (int Width, int Height)? target, RecodeOptions recode, IImageProcessingService service, CancellationToken ct)
    {
        return (region, target) switch
        {
            ({ } visible, { } size) => ((ICroppingDownsampler)service).CropAndDownsample(image, visible, size.Width, size.Height, recode, ct),
            ({ } visible, null) => service.CropAndRecode(image, visible, recode, ct),
            (null, { } size) => service.Downsample(image, size.Width, size.Height, recode, ct),
            _ => image.ReadAllBytes(),
        };
    }

    // Replaces the data of a PNG image without transparency by a JPEG image, if that is smaller (FR-LOW-064).
    private static bool ToJpeg(ref ReadOnlyMemory<byte> data, int quality, CancellationToken ct)
    {
        using var image = RasterImage.Decode(data.Span, new DecodeOptions { Color = ColorConversion.KeepProfile }, ct);
        if (!IsOpaque(image))
        {
            return false;
        }

        using var output = new MemoryStream();
        image.Encode(output, new JpegEncoderOptions(quality), ct);
        if (output.Length >= data.Length)
        {
            return false;
        }

        data = output.ToArray();
        return true;
    }

    // Formats with a palette count as transparent, because their colors are few and PNG suits them better.
    private static bool IsOpaque(RasterImage image)
    {
        (int bytes, int alpha, int size) = image.PixelFormat switch
        {
            PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.Rgb24 or PixelFormat.Rgb48 => (0, 0, 0),
            PixelFormat.GrayAlpha16 => (2, 1, 1),
            PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied => (4, 3, 1),
            PixelFormat.Rgba64 => (8, 6, 2),
            _ => (-1, 0, 0),
        };
        if (bytes <= 0)
        {
            return bytes == 0;
        }

        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                if (row.Slice((x * bytes) + alpha, size).ContainsAnyExcept((byte)255))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Apply(Presentation presentation, List<Change> changes, BlipCompression state)
    {
        if (changes.Count == 0)
        {
            return;
        }

        PresentationVersion stamp = presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            foreach (Change change in changes)
            {
                presentation.Images.ReplaceEverywhere(change.Image.Image, presentation.Images.Add(change.Data));
                for (int i = 0; i < change.Image.Uses.Count; i++)
                {
                    ImageUse use = change.Image.Uses[i];
                    if (change.SourceRects is { } rects)
                    {
                        ImageUseAnalyzer.SetSourceRect(use, rects[i]);
                    }

                    if (use.Usage is { Kind: ImageUsageKind.Picture, Node: PictureFrame frame })
                    {
                        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip with { Compression = state } };
                    }
                }

                // Content that is kept as it was read can still name the old image; then it stays.
                _ = presentation.Images.Remove(change.Image.Image);
            }
        }
        finally
        {
            stamp.EndBatch(presentation, changed: false);
        }
    }

    private static void Report(DiagnosticsReporter reporter, PresentationImage image, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageNotCompressed;
        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(
                new Diagnostic
                {
                    Code = descriptor.Code,
                    Severity = descriptor.DefaultSeverity,
                    Category = descriptor.Category,
                    Message = "An image was not compressed: " + reason + ".",
                    ElementRef = image.Ref,
                    Arguments = [new("reason", reason)],
                },
                image.Ref);
        }
    }

    private sealed record Change(AnalyzedImage Image, ReadOnlyMemory<byte> Data, IReadOnlyList<RelativeRect?>? SourceRects, ImageCompressionItem Item);
}
