// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Charts;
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

    private static readonly RenderOptions s_defaults = new();

    private readonly Lock _gate = new();
    // Weak on the slide, so that a removed one does not stay for its measurement.
    private readonly ConditionalWeakTable<Slide, Kept> _slides = [];
    private IFontProvider? _fonts;
    private Presentation? _presentation;
    private RenderSession? _session;
    private ClockProbe? _clock;
    private (Slide Slide, Backdrop Backdrop)? _backdrop;
    private bool _isDisposed;

    internal LayoutMeasurement(RenderOptions? options, IFontProvider fonts)
        : this(options)
    {
        _fonts = fonts;
    }

    private RenderOptions Options => options ?? s_defaults;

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
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            Presentation presentation = slide.HomePresentation;
            SlideStamp stamp = SlideSceneMemo.For(presentation).StampOf(slide);
            IFontProvider? fonts = SlideSceneMemo.Allows(Options) ? CachingRenderer.SharedFonts(Options, _fonts) : null;
            if (_slides.TryGetValue(slide, out Kept? kept) && (kept.Version == presentation.Version || (kept.FontVersion is { } known && known == fonts?.Version && kept.Stamp == stamp)))
            {
                return kept.Measurement;
            }

            RenderSession session = SessionOf(presentation);
            long? fontVersion = fonts?.Version;
            (SlideMeasurement measurement, Backdrop backdrop) = Measure(session, slide, cancellationToken);
            _ = KeepBackdrop(slide, backdrop);

            // What a date or time field shows is measured again for the next version.
            _slides.AddOrUpdate(slide, new Kept(measurement, presentation.Version, stamp, _clock!.WasRead ? null : fontVersion));
            return measurement;
        }
    }

    /// <summary>Gets the layout of a chart with the fonts and limits of the service; the layout is that of the drawing. It has the decisions, which findings and agents are told.</summary>
    internal ChartLayout LayOut(ChartFrame frame, CancellationToken cancellationToken)
    {
        var layout = new ChartLayoutOptions { Fonts = options?.Fonts, Limits = options?.ChartLimits ?? ChartRenderLimits.Default, Charts = options?.Charts ?? ChartRenderOptions.Default, IncludeTrace = true };
        return ChartLayoutCache.Get(frame, layout, _fonts ?? ChartLayoutCache.GetFonts(options?.Fonts), cancellationToken);
    }

    /// <summary>Gets the scorer of chart types with the fonts of the service.</summary>
    internal ChartReadabilityScorer CreateScorer()
    {
        return new ChartReadabilityScorer(_fonts ?? ChartLayoutCache.GetFonts(options?.Fonts));
    }

    /// <summary>Lays out the frame of a chart as it would be with other input, to try a change.</summary>
    internal ChartFrameLayout Try(ChartFrame frame, ChartRun run, ChartRenderInput input, CancellationToken cancellationToken)
    {
        var text = ChartTextMeasurer.Create(_fonts ?? ChartLayoutCache.GetFonts(options?.Fonts), frame, input.Theme, cancellationToken);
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
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            RenderSession session = SessionOf(slide.HomePresentation);
            Backdrop backdrop = _backdrop is { } kept && kept.Slide == slide
                ? kept.Backdrop
                : KeepBackdrop(slide, new Backdrop(session, session.BuildPage(new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide)), cancellationToken)));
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
            _isDisposed = true;
            _backdrop?.Backdrop.Dispose();
            _backdrop = null;
            _session?.Dispose();
            _session = null;
            _presentation = null;
            _slides.Clear();
        }
    }

    /// <summary>Gets the fonts that a presentation is measured with.</summary>
    internal IFontProvider GetFonts(Presentation presentation)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return SessionOf(presentation).FontProvider;
        }
    }

    private RenderSession SessionOf(Presentation presentation)
    {
        if (_session is null || !ReferenceEquals(_presentation, presentation) || _session.PresentationVersion != presentation.Version)
        {
            _backdrop?.Backdrop.Dispose();
            _backdrop = null;
            _session?.Dispose();
            _session = null;
            _clock = new ClockProbe(Options.Time);
            _session = RenderSession.Create(presentation, Options with { Time = _clock }, _fonts);
            _presentation = presentation;
        }

        return _session;
    }

    // The drawing of one slide is kept: the rules ask for the slides one after the other.
    private Backdrop KeepBackdrop(Slide slide, Backdrop backdrop)
    {
        _backdrop?.Backdrop.Dispose();
        _backdrop = (slide, backdrop);
        return backdrop;
    }

    private static (SlideMeasurement Measurement, Backdrop Backdrop) Measure(RenderSession session, Slide slide, CancellationToken cancellationToken)
    {
        ScenePage page = session.BuildPage(new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide)), cancellationToken);
        string prefix = ElementRef.Of(slide).ToString() + "/";
        SizeF size = page.DisplayList.PageSize;
        var texts = page.Texts.GroupBy(static text => text.Ref, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.ToList(), StringComparer.Ordinal);
        var backdrop = new Backdrop(session, page);
        EffectiveTheme theme = slide.GetEffectiveTheme();
        var elements = new List<ElementMeasurement>(page.Metrics.Elements.Count);
        var seen = new HashSet<ElementRef>();
        foreach (ElementMetrics element in page.Metrics.Elements)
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
                element.Ref, element.GeometryBounds, element.VisualBounds, float.IsFinite(element.OffPageFraction) ? element.OffPageFraction : 0, text));
        }

        return (new SlideMeasurement(size, elements), backdrop);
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

    // A measurement holds for its version, and with a font version for as long as the stamp of the slide and the fonts stay the same.
    private sealed record Kept(SlideMeasurement Measurement, long Version, SlideStamp Stamp, long? FontVersion);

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
