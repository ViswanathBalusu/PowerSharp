// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Lint;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Text;

/// <summary>How a run is written as text.</summary>
/// <param name="Segments">Its segments.</param>
/// <param name="Font">The declared face, or <see langword="null"/> for the fonts of the viewer.</param>
/// <param name="Engine">The face as the font engine reads it.</param>
internal sealed record SvgTextPlan(IReadOnlyList<SvgTextSegment> Segments, SvgFontFace? Font, FontFace Engine);

/// <summary>
/// Writes the glyph runs of a document as text (T29.08.01, FR-SVG-060 to FR-SVG-063, FR-SVG-072): one <c>text</c> element per run with one <c>tspan</c>,
/// which holds a <c>tspan</c> per segment.
/// </summary>
internal sealed class SvgTextWriter
{
    /// <summary>The style that keeps a browser from inventing a bold or slanted face.</summary>
    public const string NoSynthesis = "font-synthesis:none";

    private readonly SvgProfile _profile;
    private readonly SvgTextMode _mode;
    private readonly SvgFontMode _fontMode;
    private readonly SvgFontFaces _fonts;
    private readonly string? _language;
    private readonly DiagnosticsReporter? _reporter;

    /// <summary>Creates a writer for a document.</summary>
    /// <param name="definitions">The definitions of the document.</param>
    /// <param name="fonts">The fonts of the document.</param>
    /// <param name="profile">The SVG profile.</param>
    /// <param name="mode">Whether text is written as text at all.</param>
    /// <param name="fontMode">Where the fonts come from.</param>
    /// <param name="documentLanguage">The language of the root element, or <see langword="null"/>.</param>
    /// <param name="reporter">Receives <c>PS2906</c>, or <see langword="null"/>.</param>
    public SvgTextWriter(
        SvgDefinitions definitions,
        SvgFontFaces fonts,
        SvgProfile profile = SvgProfile.Svg11,
        SvgTextMode mode = SvgTextMode.Text,
        SvgFontMode fontMode = SvgFontMode.EmbedWoff2,
        string? documentLanguage = null,
        DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(fonts);
        _fonts = fonts;
        _profile = profile;
        _mode = mode;
        _fontMode = fontMode;
        _language = documentLanguage;
        _reporter = reporter;
        Outlines = new SvgGlyphOutlines(definitions, profile);
    }

    /// <summary>Gets the writer of glyph outlines.</summary>
    public SvgGlyphOutlines Outlines { get; }

    /// <summary>Gets what notes the runs that the hybrid rule writes as outlines, or <see langword="null"/>.</summary>
    public SvgWriteLog? Log { get; init; }

    /// <summary>Gets the number of runs written as outlines.</summary>
    public int OutlinedRuns { get; private set; }

    /// <summary>Decides the form of a run (spec 29 section 6.4, step 1).</summary>
    /// <param name="run">The run.</param>
    /// <returns>How to write it as text, or <see langword="null"/> when it is written as outlines.</returns>
    public SvgTextPlan? Plan(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (_mode == SvgTextMode.Outlines)
        {
            return null;
        }

        SvgFontUse use = _fonts.Use(run.Face);
        if (use.Engine is not { } engine || (use.Font is null && !use.ByName && _fontMode != SvgFontMode.SystemOnly))
        {
            return null;
        }

        SvgTextVerdict verdict = SvgHybridTextPolicy.Judge(run, engine);
        if (verdict != SvgTextVerdict.Text)
        {
            if (verdict != SvgTextVerdict.MissingGlyph)
            {
                Log?.AddOutlines(string.IsNullOrEmpty(run.Language) ? _language : run.Language);
            }

            if (verdict != SvgTextVerdict.MissingGlyph && _reporter is { } reporter && reporter.IsEnabled(DiagnosticDescriptors.TextWrittenAsOutlinesByHybrid))
            {
                reporter.Report(DiagnosticDescriptors.TextWrittenAsOutlinesByHybrid, deduplicationKey: "PS2906");
            }

            return null;
        }

        List<SvgTextSegment> segments = SvgTextSegmenter.Split(run);
        return segments.Count == 0 ? null : new SvgTextPlan(segments, use.Font, engine);
    }

    /// <summary>Counts a run that is written as outlines and writes the invisible text over it (FR-SVG-068).</summary>
    /// <param name="body">The buffer.</param>
    /// <param name="run">The run, whose outlines have been written.</param>
    /// <param name="overlay">Whether the invisible text is wanted.</param>
    public void EndOutlined(SvgPageBuffer body, GlyphRun run, bool overlay)
    {
        OutlinedRuns++;
        if (overlay)
        {
            WriteOverlay(body, run);
        }
    }

    /// <summary>Writes the characters of a run as invisible text (FR-SVG-068).</summary>
    /// <param name="body">The buffer.</param>
    /// <param name="run">The run.</param>
    /// <param name="transform">The matrix from the space of the run to the space of the buffer, or <see langword="null"/> when they are the same.</param>
    public void WriteOverlay(SvgPageBuffer body, GlyphRun run, Matrix3x2? transform = null)
    {
        SvgOverlayText.Write(body, run, _profile, LanguageOf(run), transform);
    }

    /// <summary>Writes a run as text.</summary>
    /// <param name="body">The buffer.</param>
    /// <param name="run">The run.</param>
    /// <param name="plan">What <see cref="Plan"/> gave.</param>
    /// <param name="writePaint">Writes the fill and stroke attributes.</param>
    /// <param name="boldColor">The color of the stroke that makes the run bold, or <see langword="null"/> when the run is not emboldened.</param>
    /// <param name="writeSpan">Writes the attributes of the run <c>tspan</c>, or <see langword="null"/>.</param>
    public void Write(SvgPageBuffer body, GlyphRun run, SvgTextPlan plan, Action<SvgPageBuffer> writePaint, ColorF? boldColor, Action<SvgPageBuffer>? writeSpan)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(writePaint);
        if (plan.Font is { } font)
        {
            _fonts.Add(font, plan.Segments);
        }

        _ = body.StartElement("text");
        if (run.SyntheticStyle.IsOblique)
        {
            Matrix3x2 skew = SyntheticStyle.ObliqueTransform(run.Origin, run.SyntheticStyle.ObliqueAngle);
            _ = body.AttributeMatrix("transform", skew.M11, skew.M12, skew.M21, skew.M22, skew.M31, skew.M32);
        }

        bool lists = plan.Segments[0].Y is not null;
        if (!lists)
        {
            _ = body.Attribute("y", run.Origin.Y);
        }

        if (plan.Font is not null)
        {
            _ = body.Attribute("font-family", plan.Font.Family);
        }
        else
        {
            WriteSystemFont(body, plan.Engine);
        }

        _ = body.Attribute("font-size", run.EmSize);
        writePaint(body);
        if (boldColor is { } color)
        {
            SvgPaintWriter.WriteStroke(body, color);
            _ = body.Attribute("stroke-width", (double)run.SyntheticStyle.BoldWidth * run.EmSize).Attribute("stroke-linejoin", "round");
        }

        WriteSpaceAndLanguage(body, _profile, NoSynthesis, LanguageOf(run));
        _ = body.StartElement("tspan");
        writeSpan?.Invoke(body);
        foreach (SvgTextSegment segment in plan.Segments)
        {
            _ = body.StartElement("tspan").Attribute("x", FormatList(segment.X, body.CoordinateDecimals));
            if (segment.Y is { } y)
            {
                _ = body.Attribute("y", FormatList(y, body.CoordinateDecimals));
            }

            _ = body.Text(segment.Text).EndElement();
        }

        _ = body.EndElement().EndElement();
    }

    /// <summary>Writes the attributes that keep spaces, the style and the language of a text element (FR-SVG-060, FR-SVG-072).</summary>
    /// <param name="body">The buffer, in a start tag.</param>
    /// <param name="profile">The SVG profile.</param>
    /// <param name="style">Further declarations, or <see langword="null"/>.</param>
    /// <param name="language">The language, or <see langword="null"/>.</param>
    public static void WriteSpaceAndLanguage(SvgPageBuffer body, SvgProfile profile, string? style, string? language)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (profile == SvgProfile.Svg11)
        {
            _ = body.Attribute("xml:space", "preserve");
        }
        else
        {
            style = style is null ? "white-space:pre" : style + ";white-space:pre";
        }

        if (style is not null)
        {
            _ = body.Attribute(SvgLayerWriter.StyleAttribute, style);
        }

        if (language is not null)
        {
            _ = body.Attribute(profile == SvgProfile.Svg11 ? "xml:lang" : "lang", language);
        }
    }

    /// <summary>Gives the language of a run when the root element does not say the same.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The language tag, or <see langword="null"/>.</returns>
    public string? LanguageOf(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return string.IsNullOrEmpty(run.Language) || string.Equals(run.Language, _language, StringComparison.OrdinalIgnoreCase) ? null : run.Language;
    }

    /// <summary>Names the generic family that stands in for a face that the viewer does not have.</summary>
    /// <param name="family">The family name.</param>
    /// <returns><c>monospace</c>, <c>serif</c> or <c>sans-serif</c>.</returns>
    public static string GenericFamily(string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        if (ContainsAny(family, "Mono", "Consolas", "Courier", "Code"))
        {
            return "monospace";
        }

        bool sans = ContainsAny(family, "Sans", "Gothic");
        return !sans && ContainsAny(family, "Serif", "Times", "Georgia", "Cambria", "Garamond", "Palatino", "Century", "Book Antiqua", "Baskerville", "Constantia", "Mincho", "Song", "SimSun", "Roman")
            ? "serif"
            : "sans-serif";
    }

    private static bool ContainsAny(string text, params ReadOnlySpan<string> parts)
    {
        foreach (string part in parts)
        {
            if (text.Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // FR-SVG-063: the family of the face and a generic one, with the weight and the style that select the face among those of its family.
    private static void WriteSystemFont(SvgPageBuffer body, FontFace face)
    {
        _ = body.Attribute("font-family", SvgFontFaces.CssString(face.FamilyName, '\'') + ", " + GenericFamily(face.FamilyName))
            .Attribute("font-weight", face.Weight)
            .Attribute("font-style", face.IsItalic ? "italic" : "normal");
    }

    private static string FormatList(float[] values, int decimals)
    {
        var text = new StringBuilder(values.Length * 8);
        for (int i = 0; i < values.Length; i++)
        {
            if (i != 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(SvgNumberFormat.Format(values[i], decimals));
        }

        return text.ToString();
    }
}
