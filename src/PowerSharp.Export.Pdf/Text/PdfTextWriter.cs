// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>The settings of a <see cref="PdfTextWriter"/>, from <c>PdfFontOptions</c>, <c>PdfAccessibilityOptions</c> and the profile.</summary>
internal sealed record PdfTextSettings
{
    /// <summary>Gets the defaults.</summary>
    public static PdfTextSettings Default { get; } = new();

    /// <summary>Gets the font settings.</summary>
    public PdfFontOptions Fonts { get; init; } = new();

    /// <summary>Gets a value that tells whether right-to-left runs get their text in logical order (FR-PDF-193).</summary>
    public bool ActualTextForRtl { get; init; } = true;

    /// <summary>Gets the resolution of runs that are drawn as pixels, per inch of the page.</summary>
    public float IslandDpi { get; init; } = PlannerOptions.Default.EffectiveIslandDpi;

    /// <summary>Gets the PDF/A part, or 0.</summary>
    public int PdfAPart { get; init; }

    /// <summary>Gets a value that tells whether every glyph needs a text (FR-PDF-191).</summary>
    public bool RequiresText { get; init; }

    /// <summary>Gets a value that tells whether the profile is an accessibility or archiving one, which embeds every font (FR-PDF-201).</summary>
    public bool RequiresEmbedding { get; init; }

    /// <summary>Gets a value that tells whether glyph 0 must not be shown (FR-PDF-192).</summary>
    public bool OutlinesNotdef { get; init; }

    /// <summary>Gets the faces for the invisible text of fonts that may not be embedded, best first.</summary>
    public IReadOnlyList<IFontFaceRef> FallbackFaces { get; init; } = [];

    /// <summary>Gets the reporter, or <see langword="null"/>.</summary>
    public DiagnosticsReporter? Diagnostics { get; init; }
}

/// <summary>
/// The text of one document (spec 27 sections 4.11, 6.8 and 6.9): chooses how each run is written, registers its glyphs in the fonts and their text in
/// the ToUnicode CMaps, and writes the text objects. The page emitter paints; this class knows no paints.
/// </summary>
internal sealed class PdfTextWriter
{
    private readonly PdfFontRegistry _fonts;
    private readonly CommonFontPolicy _commonFonts;
    private readonly EmbeddingPermissionPolicy _permissions;
    private readonly PdfFontBodyRouter _embedders;
    private readonly PdfTextSettings _settings;
    private readonly ActualTextPlanner _planner;
    private readonly Dictionary<IFontFaceRef, FaceState> _faces = [];
    private readonly HashSet<IFontFaceRef> _outlined = [];
    private readonly HashSet<(GlyphRun Run, Matrix3x2 ToPage)> _islandRuns = [];
    private DisplayList? _page;
    private HashSet<(GlyphRun Run, Matrix3x2 ToPage)>? _drawnRuns;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="objects">The object layer.</param>
    /// <param name="fonts">The fonts of the document.</param>
    /// <param name="embedders">The writers of the fonts.</param>
    /// <param name="settings">The settings.</param>
    public PdfTextWriter(PdfObjectWriter objects, PdfFontRegistry fonts, PdfFontBodyRouter embedders, PdfTextSettings settings)
    {
        _fonts = fonts;
        _embedders = embedders;
        _settings = settings;
        _commonFonts = new CommonFontPolicy(
            new CommonFontSettings
            {
                EmbedCommonFontsForAscii = settings.Fonts.EmbedCommonFontsForAscii,
                AdditionalCommonFamilies = settings.Fonts.AdditionalCommonFamilies,
                RequiresEmbedding = settings.RequiresEmbedding,
                Diagnostics = settings.Diagnostics,
            },
            objects);
        _permissions = new EmbeddingPermissionPolicy(new EmbeddingPermissionSettings
        {
            Embedding = settings.Fonts.Embedding,
            Restricted = settings.Fonts.Restricted,
            FallbackFaces = settings.FallbackFaces,
            Diagnostics = settings.Diagnostics,
        });
        Unicode = new ToUnicodeBuilder();
        _planner = new ActualTextPlanner(Unicode, new UnmappedGlyphPolicy(settings.RequiresText), settings.ActualTextForRtl, settings.OutlinesNotdef);
    }

    /// <summary>Gets the texts of the glyphs.</summary>
    public ToUnicodeBuilder Unicode { get; }

    /// <summary>Gets or sets the writer of runs that are drawn as pixels.</summary>
    public IRestrictedRunRasterizer? Rasterizer { get; set; }

    /// <summary>Gets the number of faces of which some text was drawn as outlines or pixels because of the face.</summary>
    public int OutlinedFaceCount => _outlined.Count;

    /// <summary>Gets the number of fonts that are named and not embedded.</summary>
    public int NotEmbeddedCount => _commonFonts.FontCount;

    /// <summary>Adds the fonts that are not embedded to the objects at the end of the document.</summary>
    /// <param name="queue">The queue.</param>
    public void Schedule(DeferredObjectQueue queue)
    {
        _commonFonts.Schedule(queue);
    }

    /// <summary>Starts a page.</summary>
    /// <param name="page">The page, as it is written.</param>
    public void BeginPage(DisplayList page)
    {
        _page = page;
        _drawnRuns = null;
        _islandRuns.Clear();
    }

    /// <summary>Chooses how a run is written.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The decision; its rendering is <see cref="PdfTextRendering.TextOperators"/> also for a common font that is not embedded.</returns>
    /// <exception cref="PdfExportException">The font may not be embedded and the options ask for an error (<c>PS2717</c>).</exception>
    public FontEmbeddingDecision Decide(GlyphRun run)
    {
        FaceState state = GetState(run.Face);
        if (state.Decision.Rendering == PdfTextRendering.Outline)
        {
            _ = _outlined.Add(run.Face);
        }

        return state.Decision;
    }

    /// <summary>Chooses the rendering of a run whose font may be embedded, from its synthetic style.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The rendering.</returns>
    public PdfTextRendering ChooseStyle(GlyphRun run)
    {
        return SyntheticStylePolicy.Choose(run.SyntheticStyle, _settings.Fonts.SyntheticStyles);
    }

    /// <summary>Tells whether a run is drawn as pixels because its font may not be embedded.</summary>
    /// <param name="run">The run.</param>
    /// <returns><see langword="true"/> for a raster island.</returns>
    public bool IsRasterized(GlyphRun run)
    {
        return GetState(run.Face).Decision.Rendering == PdfTextRendering.Raster;
    }

    /// <summary>Registers a run in the fonts of the document and of a content stream.</summary>
    /// <param name="run">The run, whose decision is <see cref="PdfTextRendering.TextOperators"/>.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <returns>What the text operators need.</returns>
    public ShownRun Use(GlyphRun run, PdfResourceScope resources)
    {
        int count = run.GlyphCount;
        ushort[] codes = new ushort[count];
        int[] widths = new int[count];
        if (_commonFonts.TryUse(run) is { } common)
        {
            for (int i = 0; i < count; i++)
            {
                codes[i] = run.SourceText[run.GetCluster(i).Start];
                widths[i] = common.Widths[codes[i] - PdfCommonFont.FirstChar];
            }

            return new ShownRun(run, codes, widths, 1, [CommonFontPolicy.NameIn(resources, common)], null);
        }

        FaceState state = GetState(run.Face);
        PdfFont[] fonts = _fonts.UseParts(run.Face, state.Decision.Embedding, run.GlyphIds);
        for (int i = 0; i < count; i++)
        {
            codes[i] = (ushort)run.GetGlyphId(i);
            widths[i] = state.GetWidth(codes[i]);
        }

        string[] names = new string[fonts.Length];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = i > 0 && ReferenceEquals(fonts[i], fonts[i - 1]) ? names[i - 1] : PdfFontRegistry.NameIn(resources, fonts[i]);
        }

        return new ShownRun(run, codes, widths, 2, names, fonts);
    }

    /// <summary>Divides a run into text objects; see <see cref="ActualTextPlanner.Plan"/>.</summary>
    /// <param name="shown">The run.</param>
    /// <param name="hidden">Whether the text is extracted from somewhere else.</param>
    /// <param name="wholeRun">Whether the run must stay one text object.</param>
    /// <returns>The parts.</returns>
    public List<TextSegment> Plan(ShownRun shown, bool hidden = false, bool wholeRun = false)
    {
        return _planner.Plan(shown, hidden, wholeRun);
    }

    /// <summary>Writes one part of a run as a text object, in the graphics state that is set.</summary>
    /// <param name="content">The content stream, outside a text object.</param>
    /// <param name="shown">The run.</param>
    /// <param name="segment">The part.</param>
    public static void WriteText(PdfContentWriter content, ShownRun shown, in TextSegment segment)
    {
        if (segment.ActualText is not null)
        {
            OutlineTextWriter.BeginActualText(content, segment.ActualText, OutlineTextWriter.SpanTag);
        }

        content.WriteOperator("BT"u8);
        GlyphRunWriter.Show(content, shown, segment.Start, segment.End);
        content.WriteOperator("ET"u8);
        if (segment.ActualText is not null)
        {
            OutlineTextWriter.EndMarkedContent(content);
        }
    }

    /// <summary>Writes a run as text that is not painted.</summary>
    /// <param name="content">The content stream, outside a text object.</param>
    /// <param name="run">The run, whose font may be embedded.</param>
    /// <param name="resources">The resources of the content stream.</param>
    public void WriteInvisible(PdfContentWriter content, GlyphRun run, PdfResourceScope resources)
    {
        ShownRun shown = Use(run, resources);
        content.SetTextRenderMode((int)TextRenderMode.Invisible);
        foreach (TextSegment segment in Plan(shown))
        {
            if (!segment.AsOutline)
            {
                WriteText(content, shown, segment);
            }
        }
    }

    /// <summary>Writes a run that is part of the pixels of a raster island as text that is not painted (FR-PDF-097), once per place on the page.</summary>
    /// <param name="content">The content stream; its space is that of the run.</param>
    /// <param name="run">The run.</param>
    /// <param name="toPage">The matrix from the space of the run to the page.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <returns>Whether the text was written; not when the page has it already or the font may not be embedded.</returns>
    public bool TryWriteIslandText(PdfContentWriter content, GlyphRun run, Matrix3x2 toPage, PdfResourceScope resources)
    {
        (GlyphRun, Matrix3x2) key = (run, Quantize(toPage));
        if (GetDrawnRuns().Contains(key) || !_islandRuns.Add(key))
        {
            return false;
        }

        FontEmbeddingDecision decision = GetState(run.Face).Decision;
        GlyphRun? shown = decision.Rendering switch
        {
            PdfTextRendering.TextOperators => run,
            PdfTextRendering.Raster => RestrictedRunRasterizer.Substitute(run, decision.InvisibleTextFace!),
            _ => null,
        };
        if (shown is null)
        {
            return false;
        }

        WriteInvisible(content, shown, resources);
        return true;
    }

    private static Matrix3x2 Quantize(Matrix3x2 matrix)
    {
        return new Matrix3x2(Round(matrix.M11), Round(matrix.M12), Round(matrix.M21), Round(matrix.M22), Round(matrix.M31), Round(matrix.M32));

        static float Round(float value)
        {
            return MathF.Round(value * 100f) / 100f;
        }
    }

    // The runs that commands of the page show themselves, with their place.
    private HashSet<(GlyphRun Run, Matrix3x2 ToPage)> GetDrawnRuns()
    {
        if (_drawnRuns is null)
        {
            _drawnRuns = [];
            if (_page is { CommandCount: > 0 } page)
            {
                var all = IslandRequest.ForCommandRange(page, 0, page.CommandCount, new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height), 72f, IslandBackground.Transparent);
                foreach ((GlyphRun run, Matrix3x2 toPage) in RasterIslandWriter.FindGlyphRuns(all))
                {
                    _ = _drawnRuns.Add((run, Quantize(toPage)));
                }
            }
        }

        return _drawnRuns;
    }

    private FaceState GetState(IFontFaceRef face)
    {
        if (_faces.TryGetValue(face, out FaceState? state))
        {
            return state;
        }

        FontEmbeddingDecision decision = _permissions.Decide(face);
        if (decision.IsEmbedded && !_embedders.CanEmbed(face))
        {
            decision = new FontEmbeddingDecision(decision.Permission, decision.NoSubsetting, PdfTextRendering.Outline, decision.Embedding, null, PdfFontEmbedding.Subset);
        }

        FontFace? opened = decision.IsEmbedded ? face as FontFace ?? FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex })[0] : null;
        state = new FaceState(decision, opened);
        _faces.Add(face, state);
        return state;
    }

    private sealed class FaceState(FontEmbeddingDecision decision, FontFace? face)
    {
        private readonly Dictionary<ushort, int> _widths = [];

        public FontEmbeddingDecision Decision { get; } = decision;

        public int GetWidth(ushort glyph)
        {
            if (!_widths.TryGetValue(glyph, out int width))
            {
                width = WidthArrayBuilder.MeasureAdvances(face!, [glyph], default)[0];
                _widths.Add(glyph, width);
            }

            return width;
        }
    }
}
