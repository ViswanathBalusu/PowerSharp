// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint;

#pragma warning disable PSR003 // Measurements are in points, as those of the scene (spec 24 section 3.3).

/// <summary>
/// The layout measurement service of the layout lint rules (spec 38 FR-AIX-051): it builds each slide with the scene builder that renders it,
/// and reads the bounds of the elements, what their text takes and the colors behind the text from the result.
/// </summary>
/// <remarks>
/// <para>
/// A slide is built once until it changes, or something that every slide depends on, such as the theme or a layout: the rules of one lint run, and later runs, share
/// the result. The colors behind text are those of the slide drawn without its glyphs.
/// </para>
/// <para>The service is safe to use from several threads; calls are serialized. Dispose of it to free its render session.</para>
/// </remarks>
/// <param name="options">The render options, or <see langword="null"/> for the defaults.</param>
public sealed class LayoutMeasurement(RenderOptions? options = null) : ILayoutMeasurement, IDisposable
{
    // Pixels per point of the drawing that backgrounds are read from: enough for the areas behind lines of text.
    private const float SampleScale = 0.5f;

    private static readonly float[] s_across = [0.05f, 0.2f, 0.35f, 0.5f, 0.65f, 0.8f, 0.95f];
    private static readonly float[] s_down = [0.3f, 0.55f, 0.75f];

    private readonly Lock _gate = new();
    private readonly IFontProvider? _fonts;
    private (ScenePage Page, Backdrop Backdrop)? _backdrop;

    internal LayoutMeasurement(RenderOptions? options, IFontProvider fonts)
        : this(options)
    {
        _fonts = fonts;
        Scenes = new SceneLintContext(options, fonts);
    }

    /// <summary>Gets the scenes that everything here is measured from.</summary>
    internal SceneLintContext Scenes { get; } = new(options, null);

    /// <summary>Measures one slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="cancellationToken">Cancels the measurement.</param>
    /// <returns>The elements of the slide from back to front, and the parts of its tables, charts and diagrams.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public SlideMeasurement MeasureSlide(Slide slide, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slide);
        lock (_gate)
        {
            SceneLintSlide scene = Scenes.GetSlide(slide, cancellationToken);
            return scene.Measurement ??= Measure(slide, scene, cancellationToken);
        }
    }

    /// <summary>Gets the layout of a chart with the fonts and limits of the service; the layout is that of the drawing. It has the decisions, which findings and agents are told.</summary>
    internal ChartLayout LayOut(ChartFrame frame, CancellationToken cancellationToken)
    {
        var layout = new ChartLayoutOptions { Fonts = options?.Fonts, Limits = options?.ChartLimits ?? ChartRenderLimits.Default, Charts = options?.Charts ?? ChartRenderOptions.Default, IncludeTrace = true };
        return ChartLayoutCache.Get(frame, layout, _fonts ?? ChartLayoutCache.GetFonts(options?.Fonts, frame.Presentation), cancellationToken);
    }

    /// <summary>Gets the scorer of chart types with the fonts of the service.</summary>
    internal ChartReadabilityScorer CreateScorer(Presentation? presentation)
    {
        return new ChartReadabilityScorer(_fonts ?? ChartLayoutCache.GetFonts(options?.Fonts, presentation));
    }

    /// <summary>Lays out the frame of a chart as it would be with other input, to try a change.</summary>
    internal ChartFrameLayout Try(ChartFrame frame, ChartRun run, ChartRenderInput input, CancellationToken cancellationToken)
    {
        var text = ChartTextMeasurer.Create(_fonts ?? ChartLayoutCache.GetFonts(options?.Fonts, frame.Presentation), frame, input.Theme, cancellationToken);
        return ChartLayoutEngine.Layout(input, run.Layout.Area.Width, run.Layout.Area.Height, text, run.Settings.Parameters, null, cancellationToken);
    }

    /// <summary>Gets where a shape is on its slide, or <see langword="null"/> when it is not drawn.</summary>
    internal RectangleF? GetBounds(Shape shape, CancellationToken cancellationToken)
    {
        return shape.FindAncestor<Slide>() is { } slide && ElementRef.TryOf(shape, out ElementRef? reference) && MeasureSlide(slide, cancellationToken).TryFind(reference, out ElementMeasurement? found)
            ? found.GeometryBounds
            : null;
    }

    /// <summary>Gets the colors behind areas of a chart, drawn without the glyphs of the slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="frame">The chart.</param>
    /// <param name="areas">The areas in the space of the chart.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The colors of each area; none for an area beside the slide.</returns>
    internal IReadOnlyList<IReadOnlyList<ColorF>> SampleBackgrounds(Slide slide, ChartFrame frame, IReadOnlyList<ChartBox> areas, CancellationToken cancellationToken)
    {
        var colors = new List<ColorF>[areas.Count];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = [];
        }

        if (GetBounds(frame, cancellationToken) is not { } place)
        {
            return colors;
        }

        _ = SceneComponents.Default.Transforms.GetShapeTransform(frame, out SizeF size);
        Matrix3x2 toSlide = Matrix3x2.CreateScale(size.Width > 0 ? place.Width / size.Width : 1, size.Height > 0 ? place.Height / size.Height : 1) * Matrix3x2.CreateTranslation(place.X, place.Y);
        lock (_gate)
        {
            Backdrop backdrop = GetBackdrop(slide, cancellationToken);
            for (int i = 0; i < colors.Length; i++)
            {
                ChartBox area = areas[i];
                backdrop.Sample(new RectangleF((float)area.X.ToPoints(), (float)area.Y.ToPoints(), (float)area.Width.ToPoints(), (float)area.Height.ToPoints()), toSlide, colors[i], cancellationToken);
            }
        }

        return colors;
    }

    /// <summary>Frees the render session and forgets the measurements.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _backdrop?.Backdrop.Dispose();
            _backdrop = null;
            Scenes.Dispose();
        }
    }

    /// <summary>Gets the drawing of a slide, for the rules that look at what an exporter gets.</summary>
    internal DisplayList GetDisplayList(Slide slide, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Scenes.GetPage(slide, cancellationToken).DisplayList;
        }
    }

    /// <summary>Gets the fonts that a presentation is measured with.</summary>
    internal IFontProvider GetFonts(Presentation presentation)
    {
        return Scenes.GetSession(presentation).FontProvider;
    }

    /// <summary>Gets the fonts that draw the text of slides, in the order of their first use, for the exporters that tell which of them a file does not have.</summary>
    /// <param name="slides">The slides, all of one presentation.</param>
    /// <param name="cancellationToken">Cancels the walk.</param>
    /// <returns>The families, each with whether its license lets a file embed it, and where it is used.</returns>
    internal IReadOnlyList<(string Family, bool CanEmbed, IReadOnlyList<ElementRef> Refs)> GetFontPlaces(IEnumerable<Slide> slides, CancellationToken cancellationToken)
    {
        Slide[] all = [.. slides];
        if (all.Length == 0)
        {
            return [];
        }

        var fonts = new List<(string Family, bool CanEmbed, Text.RefList Refs)>();
        var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (DeckFontUse use in DeckFontUse.Of(all, GetFonts(all[0].HomePresentation), cancellationToken))
        {
            if (use.Use.Item.Face is not { } face)
            {
                continue;
            }

            bool canEmbed = FontNotEmbeddableRule.CanEmbed(face);
            if (!places.TryGetValue(face.FamilyName, out int index))
            {
                places.Add(face.FamilyName, index = fonts.Count);
                fonts.Add((face.FamilyName, canEmbed, new Text.RefList()));
            }

            // One style of a family may have another license than the others.
            fonts[index].Refs.Add(use.Ref);
            fonts[index] = fonts[index] with { CanEmbed = fonts[index].CanEmbed && canEmbed };
        }

        return [.. fonts.Select(static font => (font.Family, font.CanEmbed, font.Refs.Refs))];
    }

    // The drawing of one slide is kept: the rules ask for the slides one after the other.
    private Backdrop GetBackdrop(Slide slide, CancellationToken cancellationToken)
    {
        ScenePage page = Scenes.GetPage(slide, cancellationToken);
        if (_backdrop is { } kept && ReferenceEquals(kept.Page, page))
        {
            return kept.Backdrop;
        }

        _backdrop?.Backdrop.Dispose();
        var backdrop = new Backdrop(Scenes.GetSession(slide.HomePresentation), page);
        _backdrop = (page, backdrop);
        return backdrop;
    }

    private SlideMeasurement Measure(Slide slide, SceneLintSlide scene, CancellationToken cancellationToken)
    {
        ScenePage page = Scenes.GetPage(slide, cancellationToken);
        string prefix = ElementRef.Of(slide).ToString() + "/";
        var texts = page.Texts.GroupBy(static text => text.Ref, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.ToList(), StringComparer.Ordinal);
        Backdrop backdrop = GetBackdrop(slide, cancellationToken);
        EffectiveTheme theme = slide.GetEffectiveTheme();
        var elements = new List<ElementMeasurement>(scene.Metrics.Elements.Count);
        var seen = new HashSet<ElementRef>();
        foreach (ElementMetrics element in scene.Metrics.Elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string reference = element.Ref.ToString();

            // What the layout and the master draw on the slide is not the slide's to fix.
            if (element.Ref.Range is not null || !reference.StartsWith(prefix, StringComparison.Ordinal) || !IsFinite(element.GeometryBounds)
                || !IsFinite(element.VisualBounds) || !seen.Add(element.Ref))
            {
                continue;
            }

            TextMeasurement? text = null;
            if (element.Text is { } metrics && IsFinite(metrics.ContentBounds) && IsFinite(metrics.AvailableBounds))
            {
                var runs = new List<TextRunMeasurement>();
                if (texts.TryGetValue(reference, out List<SceneText>? drawn))
                {
                    foreach (SceneText body in drawn)
                    {
                        AddRuns(runs, element.Ref, body, theme, backdrop, cancellationToken);
                    }
                }

                text = new TextMeasurement(
                    metrics.ContentBounds,
                    metrics.AvailableBounds,
                    Math.Max(0, (double)metrics.OverflowPoints),
                    Math.Max(0, metrics.OverflowLines),
                    Math.Max(0, metrics.LineCount),
                    metrics.FontScaleApplied is > 0 and <= 1 ? metrics.FontScaleApplied : 1,
                    runs);
            }

            elements.Add(new ElementMeasurement(
                element.Ref, element.GeometryBounds, element.VisualBounds, float.IsFinite(element.OffPageFraction) ? element.OffPageFraction : 0, text,
                scene.Pictures.GetValueOrDefault(element.Ref)));
        }

        return new SlideMeasurement(scene.PageSize, elements);
    }

    private static bool IsFinite(RectangleF bounds)
    {
        return float.IsFinite(bounds.X) && float.IsFinite(bounds.Y) && float.IsFinite(bounds.Width) && float.IsFinite(bounds.Height);
    }

    private static void AddRuns(List<TextRunMeasurement> runs, ElementRef element, SceneText text, EffectiveTheme theme, Backdrop backdrop, CancellationToken cancellationToken)
    {
        // Warped text is drawn as outlines along curves, which its lines do not say.
        if (text.Body.Properties.Warp is not null)
        {
            return;
        }

        float scale = text.Layout.Autofit?.FontScale ?? 1;
        IReadOnlyList<Paragraph> paragraphs = text.Body.Paragraphs;
        for (int p = 0; p < paragraphs.Count; p++)
        {
            ElementRef? place = null;
            int offset = 0;
            foreach (InlineItem item in paragraphs[p].Items)
            {
                int start = offset;
                offset += item.AgentLength;
                if (item is not Run run || string.IsNullOrWhiteSpace(run.Text))
                {
                    continue;
                }

                EffectiveRunProperties values = run.GetEffective();
                double points = Math.Round(values.Size.ToPoints() * scale, 1, MidpointRounding.ToEven);
                if (!(points > 0) || ColorOf(values.Fill, theme) is not { } color)
                {
                    continue;
                }

                var backgrounds = new List<ColorF>();
                foreach (RectangleF line in text.Layout.GetRangeRectangles(p, start, item.AgentLength))
                {
                    backdrop.Sample(line, text.Transform, backgrounds, cancellationToken);
                }

                // A run that is not shown, or shown beside the page only, has nothing behind it.
                if (backgrounds.Count == 0)
                {
                    continue;
                }

                // The text that a diagram draws is a copy: its place is in the text of the node, whose offsets count the whole body.
                int shift = 0;
                if (place is null)
                {
                    if (ElementRef.TryOf(paragraphs[p], out ElementRef? own))
                    {
                        place = own;
                    }
                    else
                    {
                        place = ElementRef.Parse(element.ToString() + "/text");
                    }
                }

                if (place.Steps[^1].Kind == RefStepKind.Text)
                {
                    shift = AgentText.GetParagraphStart(text.Body, p);
                }

                runs.Add(new TextRunMeasurement(place.WithRange(new RefRange(shift + start, shift + offset)), points, values.Bold, color, backgrounds));
            }
        }
    }

    // The color that the glyphs are filled with; a gradient counts as the mean of its stops. Text without one color is not judged.
    internal static ColorF? ColorOf(Fill fill, EffectiveTheme theme)
    {
        switch (fill)
        {
            case SolidFill solid:
                ColorF color = theme.Resolve(solid.Color);
                return color.A > 0 ? color : null;
            case GradientFill gradient when gradient.Stops.Count > 0:
                Vector4 sum = default;
                foreach (GradientStop stop in gradient.Stops)
                {
                    ColorF at = theme.Resolve(stop.Color);
                    sum += new Vector4(at.R, at.G, at.B, at.A);
                }

                sum /= gradient.Stops.Count;
                return sum.W > 0 ? new ColorF(sum.X, sum.Y, sum.Z, sum.W) : null;
            default:
                return null;
        }
    }

    // The page drawn without glyphs, on the first use.
    private sealed class Backdrop(RenderSession session, ScenePage page) : IDisposable
    {
        private RasterImage? _image;

        public void Sample(RectangleF line, Matrix3x2 transform, List<ColorF> colors, CancellationToken cancellationToken)
        {
            RasterImage image = _image ??= Draw(cancellationToken);
            float sx = image.Width / page.DisplayList.PageSize.Width;
            float sy = image.Height / page.DisplayList.PageSize.Height;
            foreach (float down in s_down)
            {
                foreach (float across in s_across)
                {
                    var at = Vector2.Transform(new Vector2(line.X + (line.Width * across), line.Y + (line.Height * down)), transform);
                    int x = (int)MathF.Floor(at.X * sx);
                    int y = (int)MathF.Floor(at.Y * sy);
                    if (!(x >= 0 && x < image.Width && y >= 0 && y < image.Height))
                    {
                        continue;
                    }

                    Span<byte> pixel = image.GetRowSpan(y).Slice(x * 4, 4);

                    // Premultiplied pixels over the white of a page.
                    int white = 255 - pixel[3];
                    colors.Add(new ColorF(Math.Min(255, pixel[0] + white) / 255f, Math.Min(255, pixel[1] + white) / 255f, Math.Min(255, pixel[2] + white) / 255f, 1));
                }
            }
        }

        public void Dispose()
        {
            _image?.Dispose();
        }

        private RasterImage Draw(CancellationToken cancellationToken)
        {
            RasterBackendOptions backend = RasterBackendOptions.Default with { ImageMaterializer = session.ImageMaterializer };
            using var engine = new ManagedRasterEngine(backend);
            SizeF size = page.DisplayList.PageSize;
            var pixels = new PixelSize(Math.Max(1, (int)MathF.Round(size.Width * SampleScale)), Math.Max(1, (int)MathF.Round(size.Height * SampleScale)));
            return RasterPipeline.Rasterize(page.DisplayList, pixels, engine, backend, cancellationToken, skipGlyphs: true);
        }
    }
}
