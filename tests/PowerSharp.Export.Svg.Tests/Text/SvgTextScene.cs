// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>
/// Glyph runs in <see cref="SyntheticTrueTypeFont"/> (A, B, C and D are glyphs 1 to 4, the space is 5 and F is 6; the em is 1,000 units) and the document that one
/// of them gives.
/// </summary>
internal static class SvgTextScene
{
    public static readonly ColorF Black = new(0f, 0f, 0f, 1f);

    public static FontFace Face(int fsType = 0, string family = "Synth", bool italic = false, int weight = 400)
    {
        return FontFace.Load(SyntheticTrueTypeFont.Build(family: family, fsType: fsType, italicAngle: italic ? -12 : 0, weight: weight)).Single();
    }

    /// <summary>A run with one cluster per character, whose glyphs are 10 points wide, from (100, 50) at 20 points.</summary>
    public static GlyphRun Run(FontFace face, string text, uint[] glyphs, int bidiLevel = 0, string? language = null, SyntheticStyle style = default)
    {
        return Run(face, text, glyphs, [.. glyphs.Select(static (_, i) => new GlyphCluster(i, 1))], bidiLevel: bidiLevel, language: language, style: style);
    }

    public static GlyphRun Run(
        FontFace face,
        string text,
        uint[] glyphs,
        GlyphCluster[] clusters,
        PointF[]? offsets = null,
        int bidiLevel = 0,
        string? language = null,
        SyntheticStyle style = default,
        GlyphOrientation orientation = GlyphOrientation.Horizontal)
    {
        return GlyphRun.Create(
            face,
            20f,
            glyphs,
            GlyphPositions.Create([.. glyphs.Select(static _ => 10f)], offsets ?? new PointF[glyphs.Length]),
            new PointF(100f, 50f),
            orientation,
            bidiLevel,
            language,
            text,
            clusters,
            new VerticalGlyphForm[glyphs.Length],
            style);
    }

    /// <summary>The definitions and the body of a page that draws the runs, without the root element; a font is written as <c>FONT</c>.</summary>
    public static string Emit(
        IEnumerable<GlyphRun> runs,
        ColorF? fill = null,
        SvgProfile profile = SvgProfile.Svg11,
        SvgTextMode mode = SvgTextMode.Text,
        SvgFontMode fonts = SvgFontMode.EmbedWoff2,
        bool accessibility = false,
        string? language = null,
        DiagnosticsReporter? reporter = null,
        Action<DisplayListBuilder, GlyphRunId, PaintId>? draw = null,
        Action<SvgTextWriter>? inspect = null,
        Action<SvgShapeGroup>? onTextSpan = null)
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f));
        PaintId paint = builder.AddPaint(new SolidPaint(fill ?? Black));
        foreach (GlyphRun run in runs)
        {
            GlyphRunId id = builder.AddGlyphRun(run);
            if (draw is null)
            {
                builder.DrawGlyphRun(id, paint);
            }
            else
            {
                draw(builder, id, paint);
            }
        }

        var body = new SvgPageBuffer();
        var definitions = new SvgDefinitions();
        var faces = new SvgFontFaces(string.Empty, fonts, reporter);
        var writer = new SvgTextWriter(definitions, faces, profile, mode, fonts, language, reporter);
        new SvgPageEmitter(body, definitions, accessibility, profile: profile, services: new SvgPageServices { Text = writer, OnTextSpan = onTextSpan }).EmitPage(builder.Build());
        inspect?.Invoke(writer);
        using var text = new StringWriter();
        using (var output = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = output.StartElement("svg").Attribute("xmlns:xlink", "x");
            definitions.WriteTo(output, faces.PageFontCount == 0 || fonts == SvgFontMode.SystemOnly ? null : o => faces.WriteStyle(o, profile));
            body.ReplayTo(output);
            _ = output.EndElement();
            output.Finish();
        }

        string svg = text.ToString();
        int start = svg.IndexOf('>', StringComparison.Ordinal) + 1;
        return Regex.Replace(svg[start..^"</svg>".Length], "base64,[A-Za-z0-9+/=]+", "base64,FONT", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }
}
