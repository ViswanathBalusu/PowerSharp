// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Operations.Layouts;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formats;

namespace PowerSharp.AgentInterface.Operations.Compression;

/// <summary>Removes the images, sounds and videos that nothing uses (<c>removeUnusedMedia</c>, FR-LOW-200, FR-LOW-067).</summary>
public sealed record RemoveUnusedMediaOperation() : DeckOperation("removeUnusedMedia");

/// <summary>
/// Makes the deck smaller without a change that is seen (<c>compressPresentation</c>, FR-LOW-200, FR-LOW-060). The steps run in this order: unused masters, unused layouts, pictures,
/// embedded fonts, unused media. Pictures and fonts need the services of the rendering package.
/// </summary>
public sealed record CompressPresentationOperation() : DeckOperation("compressPresentation")
{
    /// <summary>Gets whether pictures are compressed; true when left out.</summary>
    public bool? CompressImages { get; init; }

    /// <summary>Gets how pictures are compressed; the defaults of <c>compressImages</c> when left out.</summary>
    public ImageCompressionJson? Images { get; init; }

    /// <summary>Gets whether embedded fonts keep only the characters in use; true when left out.</summary>
    public bool? SubsetFonts { get; init; }

    /// <summary>Gets whether masters go that no slide uses and that are not preserved; true when left out.</summary>
    public bool? RemoveUnusedMasters { get; init; }

    /// <summary>Gets whether layouts go that no slide uses and that are not preserved; true when left out.</summary>
    public bool? RemoveUnusedLayouts { get; init; }

    /// <summary>Gets whether images, sounds and videos go that nothing uses; true when left out.</summary>
    public bool? RemoveUnusedMedia { get; init; }
}

/// <summary>How <c>compressPresentation</c> compresses the pictures, with the members of <c>compressImages</c>.</summary>
public sealed record ImageCompressionJson
{
    /// <summary>Gets 330, 220, 150, 96, 72, another value from 36 to 1200, or <c>document</c>, which is the default.</summary>
    public TargetPpiJson? TargetPpi { get; init; }

    /// <summary>Gets whether cropped areas are deleted; true when left out.</summary>
    public bool? DeleteCroppedAreas { get; init; }

    /// <summary>Gets the quality of recompressed JPEG images, 1 to 100; 90 when left out.</summary>
    public int? JpegQuality { get; init; }

    /// <summary>Gets whether recompressed BMP and uncompressed TIFF images become PNG; true when left out.</summary>
    public bool? ConvertUncompressed { get; init; }

    /// <summary>Gets whether WebP, AVIF, JPEG XL and HEIC images become PNG or JPEG; true when left out.</summary>
    public bool? TranscodeIncompatible { get; init; }
}

/// <summary>Validates and applies the operations that make a deck smaller. Each step is the applier of the operation that does it alone.</summary>
internal static class CompressionOperations
{
    public static void Validate(RemoveUnusedMediaOperation operation, ValidationContext context)
    {
    }

    public static void Validate(CompressPresentationOperation operation, ValidationContext context)
    {
        if (operation.CompressImages == false && operation.Images is not null)
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, "/images", "The pictures are not compressed.", expected: ["compressImages: true", "no images"]);
        }

        CompressImagesOperations.ValidateRanges(operation.Images?.TargetPpi, operation.Images?.JpegQuality, "/images", context);

        // A service is asked for only when it has something to do, so that a deck without pictures and fonts needs none.
        if (operation.CompressImages != false && context.Layout.Images is null && HasImages(context.Presentation))
        {
            PictureErrors.Report(context, PictureErrors.NoService, "/compressImages");
        }

        if (operation.SubsetFonts != false && context.Layout.FontEmbedding is not IFontEmbedder && !context.Presentation.EmbeddedFontList.IsEmpty)
        {
            FontOperationErrors.NeedsLayout(context, "compressPresentation");
        }
    }

    public static void Apply(RemoveUnusedMediaOperation operation, ApplyContext context)
    {
        (int removed, long bytes) = RemoveMedia(context);
        context.ReportData(ToData(new JsonObject { ["removedMedia"] = removed, ["bytes"] = bytes }));
    }

    public static void Apply(CompressPresentationOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        int masters = presentation.Masters.Count;
        if (operation.RemoveUnusedMasters != false)
        {
            LayoutOps.ApplyRemoveUnusedMasters(new RemoveUnusedMastersOperation(), context);
        }

        masters -= presentation.Masters.Count;
        int layouts = presentation.Masters.Sum(static master => master.Layouts.Count);
        if (operation.RemoveUnusedLayouts != false)
        {
            LayoutOps.ApplyRemoveUnusedLayouts(new RemoveUnusedLayoutsOperation(), context);
        }

        layouts -= presentation.Masters.Sum(static master => master.Layouts.Count);
        var data = new JsonObject { ["removedMasters"] = masters, ["removedLayouts"] = layouts };
        if (operation.CompressImages != false && context.Layout.Images is not null && HasImages(presentation))
        {
            long before = presentation.Images.SumUsedBytes();
            CompressImagesOperations.Apply(
                new CompressImagesOperation
                {
                    TargetPpi = operation.Images?.TargetPpi,
                    DeleteCroppedAreas = operation.Images?.DeleteCroppedAreas,
                    JpegQuality = operation.Images?.JpegQuality,
                    ConvertUncompressed = operation.Images?.ConvertUncompressed,
                    TranscodeIncompatible = operation.Images?.TranscodeIncompatible,
                },
                context);
            data["images"] = new JsonObject { ["bytesBefore"] = before, ["bytesAfter"] = presentation.Images.SumUsedBytes() };
        }

        if (operation.SubsetFonts != false && context.Layout.FontEmbedding is IFontEmbedder embedder && !presentation.EmbeddedFontList.IsEmpty)
        {
            long before = FontBytes(presentation);
            (IReadOnlyList<string> compressed, IReadOnlyList<string> kept) = embedder.Compress(presentation);
            context.ReportChanged(ElementRef.Deck);
            data["fonts"] = new JsonObject
            {
                ["compressed"] = FontEmbeddingOperations.Names(compressed),
                ["kept"] = FontEmbeddingOperations.Names(kept),
                ["bytesBefore"] = before,
                ["bytesAfter"] = FontBytes(presentation),
            };
        }

        // Last, because the pictures above leave the images that they no longer use.
        if (operation.RemoveUnusedMedia != false)
        {
            (int removed, long bytes) = RemoveMedia(context);
            data["removedMedia"] = removed;
            data["removedMediaBytes"] = bytes;
        }

        context.ReportData(ToData(data));
    }

    // The images and media of the collections are not in the journal; a dry run leaves them.
    private static (int Count, long Bytes) RemoveMedia(ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        if (context.IsDryRun)
        {
            return (0, 0);
        }

        long before = Bytes(presentation);
        int removed = presentation.Images.RemoveUnused() + presentation.Media.RemoveUnused();
        return (removed, before - Bytes(presentation));
    }

    private static long Bytes(Presentation presentation)
    {
        return presentation.Images.Sum(static image => image.ByteLength) + presentation.Media.Sum(static asset => asset.Length);
    }

    private static long FontBytes(Presentation presentation)
    {
        return presentation.EmbeddedFontList.Sum(static font => (font.Regular?.Length ?? 0L) + (font.Bold?.Length ?? 0L) + (font.Italic?.Length ?? 0L) + (font.BoldItalic?.Length ?? 0L));
    }

    private static bool HasImages(Presentation presentation)
    {
        return presentation.Images.ListUses().Count > 0;
    }

    private static JsonElement ToData(JsonObject data)
    {
        return FontEmbeddingOperations.ToData(data);
    }
}
