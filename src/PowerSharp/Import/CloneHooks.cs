// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp;

/// <summary>
/// What one chapter does when content comes from another presentation (spec 07 section 6.7 step 5, FR-DOM-283). The hooks run in the order of <see cref="CloneHooks.All"/>.
/// </summary>
/// <param name="Name">The name, for messages and tests.</param>
internal sealed record CloneHook(string Name)
{
    /// <summary>Gets what replaces the resources of the source in the detached copy of a shape, or <see langword="null"/>.</summary>
    public Action<ShapeImporter, Shape>? OnShape { get; init; }

    /// <summary>Gets what runs once when every page of the import has been copied, or <see langword="null"/>.</summary>
    public Action<ShapeImporter>? OnCompleted { get; init; }
}

/// <summary>The static table of the clone hooks (AP6: nothing is found by reflection).</summary>
internal static class CloneHooks
{
    /// <summary>Gets the hooks of the chapters, in the order in which they run.</summary>
    public static ImmutableArray<CloneHook> All { get; } =
    [
        new CloneHook("pictures") { OnShape = ImportFormat },
        new CloneHook("media") { OnShape = static (importer, clone) => (clone as MediaFrame)?.ImportMedia(importer.Target.Media) },
        new CloneHook("ole") { OnShape = ImportOle },
        new CloneHook("model3D") { OnShape = ImportModel },
        new CloneHook("charts") { OnShape = ImportChart },
        new CloneHook("smartArt") { OnShape = ImportDiagram },
        new CloneHook("fonts") { OnCompleted = ImportFonts },
    ];

    private static void ImportFormat(ShapeImporter importer, Shape clone)
    {
        ShapeFormat? format = clone switch
        {
            AutoShape shape => shape.FormatOrNull,
            Connector connector => connector.FormatOrNull,
            PictureFrame picture => picture.FormatOrNull,
            ZoomFrame zoom => zoom.FormatOrNull,
            _ => null,
        };
        format?.MapImages(importer.Images.Map, importer.Images.Map);
        (clone as GroupShape)?.FormatOrNull?.MapImages(importer.Images.Map, importer.Images.Map);
        if (clone is ZoomFrame { Image: { } image } frame)
        {
            frame.Image = (PictureFill)importer.Images.Map(image);
        }
    }

    private static void ImportOle(ShapeImporter importer, Shape clone)
    {
        if (clone is OleObjectFrame ole)
        {
            // The data of a loaded object is read from its package on demand, which the copy must not depend on.
            OleObjectSource source = ole.Source is EmbeddedOle { Data: { } data } ? new EmbeddedOle(data.CopyTo(importer.Target, importer.Blobs.Import(data.Data))) : ole.Source;
            ole.SetImported(source, ole.Preview is { } preview ? (PictureFill)importer.Images.Map(preview) : null);
        }
    }

    private static void ImportModel(ShapeImporter importer, Shape clone)
    {
        if (clone is Model3DFrame model)
        {
            model.SetImported(importer.Blobs.Import(model.Model), model.Poster is { } poster ? (PictureFill)importer.Images.Map(poster) : null);
        }
    }

    // The parts of the source belong to its package; the copy has its own beside the kept graphic data.
    private static void ImportChart(ShapeImporter importer, Shape clone)
    {
        if (clone is ChartFrame { ChartIfRead: { } chart })
        {
            chart.Parts = null;
        }
    }

    private static void ImportDiagram(ShapeImporter importer, Shape clone)
    {
        if (clone is not SmartArtFrame { Diagram: { } diagram })
        {
            return;
        }

        ImageImporter images = importer.Images;
        diagram.Data.Background.Area.MapImages(images.Map, images.Map);
        diagram.Data.Background.Whole.MapImages(images.Map, images.Map);
        foreach (SmartArtPoint point in diagram.Data.Points)
        {
            point.ShapeProperties?.Format.MapImages(images.Map, images.Map);
        }

        foreach (SmartArtDrawingShape shape in diagram.Drawing?.Shapes ?? [])
        {
            shape.Properties.Format.MapImages(images.Map, images.Map);
        }
    }

    // The fonts that the source embeds and the target uses now, but does not embed.
    private static void ImportFonts(ShapeImporter importer)
    {
        IReadOnlyList<EmbeddedFont> embedded = importer.Source.FontsForReading.EmbeddedFonts;
        if (embedded.Count == 0)
        {
            return;
        }

        PresentationFonts fonts = importer.Target.Fonts;
        var used = fonts.GetUsedFonts().Select(static font => font.Typeface).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (EmbeddedFont font in embedded)
        {
            if (used.Contains(font.Typeface) && !fonts.EmbeddedFonts.Any(known => string.Equals(known.Typeface, font.Typeface, StringComparison.OrdinalIgnoreCase)))
            {
                fonts.ImportEmbeddedFont(new EmbeddedFont(font.Font, Copy(font.Regular), Copy(font.Bold), Copy(font.Italic), Copy(font.BoldItalic), font.Format == EmbeddedFontFormat.Obfuscated)
                {
                    PartNames = font.PartNames,
                    Originals = [.. font.Originals.Select(Copy)],
                    Characters = font.Characters,
                });
            }
        }

        IBlobSource? Copy(IBlobSource? data)
        {
            if (data is null)
            {
                return null;
            }

            using System.IO.Stream content = data.OpenRead();
            return importer.Target.Blobs.Get(importer.Target.Blobs.Add(content));
        }
    }
}
