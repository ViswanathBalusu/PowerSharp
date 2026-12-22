// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>Files with one glyph run, in the synthetic font whose glyphs 1 to 4 are A to D (600, 600, 700 and 550 thousandths wide) and 5 the space.</summary>
internal static class TextFiles
{
    public static readonly SizeF PageSize = new(400f, 200f);

    public static readonly SolidPaint Red = new(new ColorF(1f, 0f, 0f, 1f));

    public static FontFace Face { get; } = Load();

    public static FontFace Load(int fsType = 0)
    {
        return FontFace.Load(SyntheticTrueTypeFont.Build(postScriptName: "Synth-" + fsType, fsType: fsType)).Single();
    }

    /// <summary>A run at (50, 100) with a size of 10; without advances every glyph has 6 pt, without clusters every glyph has a character.</summary>
    public static GlyphRun Run(
        uint[] glyphs,
        string text,
        float[]? advances = null,
        PointF[]? offsets = null,
        GlyphCluster[]? clusters = null,
        int bidiLevel = 0,
        SyntheticStyle style = default,
        IFontFaceRef? face = null,
        GlyphOrientation orientation = GlyphOrientation.Horizontal,
        VerticalGlyphForm[]? forms = null,
        float size = 10f)
    {
        advances ??= [.. glyphs.Select(static _ => 6f)];
        return GlyphRun.Create(
            face ?? Face,
            size,
            glyphs,
            offsets is null ? GlyphPositions.FromAdvances(advances) : GlyphPositions.Create(advances, offsets),
            new PointF(50f, 100f),
            orientation,
            bidiLevel,
            "en",
            text,
            clusters ?? [.. glyphs.Select((_, i) => new GlyphCluster(bidiLevel % 2 == 1 ? glyphs.Length - 1 - i : i, 1))],
            forms ?? new VerticalGlyphForm[glyphs.Length],
            style);
    }

    public static DisplayList Page(GlyphRun run, Paint? fill = null, StrokeStyle? stroke = null, Paint? strokePaint = null)
    {
        return Page(builder => Draw(builder, run, fill ?? (stroke is null ? Red : null), stroke, strokePaint));
    }

    public static DisplayList Page(Action<DisplayListBuilder> draw)
    {
        var builder = new DisplayListBuilder(PageSize);
        draw(builder);
        return builder.Build();
    }

    public static void Draw(DisplayListBuilder builder, GlyphRun run, Paint? fill, StrokeStyle? stroke = null, Paint? strokePaint = null)
    {
        GlyphRunId id = builder.AddGlyphRun(run);
        PaintId? fillId = fill is null ? null : builder.AddPaint(fill);
        if (stroke is null)
        {
            builder.DrawGlyphRun(id, fillId);
        }
        else
        {
            builder.DrawGlyphRun(id, fillId, builder.AddStroke(stroke), builder.AddPaint(strokePaint!));
        }
    }

    public static byte[] Write(DisplayList page, PdfFontOptions? fonts = null, XmpIdentification? identification = null, IReadOnlyList<IFontFaceRef>? fallbacks = null)
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Text = new PdfTextSettings { Fonts = fonts ?? new PdfFontOptions(), FallbackFaces = fallbacks ?? [], IslandDpi = 192f },
            Xmp = identification is null ? null : new XmpMetadata { Identification = identification },
        };
        return ExportedPdf.Export([page], settings);
    }

    public static string Content(byte[] file)
    {
        return ExportedPdf.ContentStreams(file).Single();
    }

    public static PageText Extract(byte[] file)
    {
        return PdfTextExtractor.Extract(file).Single();
    }
}
