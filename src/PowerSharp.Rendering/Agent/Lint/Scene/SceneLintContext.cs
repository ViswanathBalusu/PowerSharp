// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// The scenes that lint rules and measured views read (spec 24 section 12, FR-SCN-524): one render session for each version of a presentation, and the metrics of each slide
/// until something that the slide shows changes.
/// </summary>
/// <remarks>
/// The metrics of every slide are kept, but only the page that was built last, because display lists are large and the rules ask for the slides one after the other.
/// The context can be used from several threads; the calls are serialized.
/// </remarks>
/// <param name="options">The render options, or <see langword="null"/> for the defaults.</param>
/// <param name="fonts">The fonts, or <see langword="null"/> for those of the options.</param>
internal sealed class SceneLintContext(RenderOptions? options, IFontProvider? fonts) : IDisposable
{
    private static readonly RenderOptions s_defaults = new();

    private readonly Lock _gate = new();

    // Weak on the slide, so that a removed one does not stay for its metrics.
    private readonly ConditionalWeakTable<Slide, SceneLintSlide> _slides = [];
    private Presentation? _presentation;
    private RenderSession? _session;
    private ClockProbe? _clock;
    private (Slide Slide, ScenePage Page)? _last;
    private bool _isDisposed;

    /// <summary>Gets how many pages were built, which tests read.</summary>
    internal int BuiltPages { get; private set; }

    /// <summary>Gets how many sessions were made, which tests read.</summary>
    internal int Sessions { get; private set; }

    private RenderOptions Options => options ?? s_defaults;

    /// <summary>Gets the metrics of a slide, from its scene.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="cancellationToken">Cancels the building of the scene.</param>
    /// <returns>The metrics; the same instance until something that the slide shows changes.</returns>
    internal SceneLintSlide GetSlide(Slide slide, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            Presentation presentation = slide.HomePresentation;
            SlideStamp stamp = SlideSceneMemo.For(presentation).StampOf(slide);
            IFontProvider? shared = SlideSceneMemo.Allows(Options) ? CachingRenderer.SharedFonts(presentation, Options, fonts) : null;
            if (_slides.TryGetValue(slide, out SceneLintSlide? kept) && kept.IsValid(presentation.Version, stamp, shared?.Version))
            {
                return kept;
            }

            long? fontVersion = shared?.Version;
            ScenePage page = Build(slide, cancellationToken);

            // What a date or time field shows is measured again for the next version.
            var built = new SceneLintSlide(page, FindPictures(slide, page.Metrics), presentation.Version, stamp, _clock!.WasRead ? null : fontVersion);
            _slides.AddOrUpdate(slide, built);
            return built;
        }
    }

    /// <summary>Gets the page of a slide, which is built again when another one was built since.</summary>
    internal ScenePage GetPage(Slide slide, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _ = GetSession(slide.HomePresentation);
            return _last is { } last && ReferenceEquals(last.Slide, slide) ? last.Page : Build(slide, cancellationToken);
        }
    }

    /// <summary>Gets how much work the page of a slide is for an export.</summary>
    internal SceneComplexity GetComplexity(Slide slide, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            SceneLintSlide scene = GetSlide(slide, cancellationToken);
            return scene.Complexity ??= SceneComplexity.Of(GetPage(slide, cancellationToken).DisplayList);
        }
    }

    /// <summary>Gets the refs of the elements that draw something on a slide, those of its layout and its master included.</summary>
    internal IReadOnlySet<string> GetDrawn(Slide slide, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            SceneLintSlide scene = GetSlide(slide, cancellationToken);
            return scene.Drawn ??= DrawnElements.Of(GetPage(slide, cancellationToken).DisplayList);
        }
    }

    /// <summary>Gets the session of the current version of a presentation; that of an earlier version is freed.</summary>
    internal RenderSession GetSession(Presentation presentation)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_session is null || !ReferenceEquals(_presentation, presentation) || _session.PresentationVersion != presentation.Version)
            {
                _last = null;
                _session?.Dispose();
                _session = null;
                _clock = new ClockProbe(Options.Time);
                // A page from a store has no text layouts.
                _session = RenderSession.Create(presentation, Options with { Time = _clock, Cache = null }, fonts);
                _presentation = presentation;
                Sessions++;
            }

            return _session;
        }
    }

    /// <summary>Frees the session and forgets the metrics.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _isDisposed = true;
            _last = null;
            _session?.Dispose();
            _session = null;
            _presentation = null;
            _slides.Clear();
        }
    }

    private ScenePage Build(Slide slide, CancellationToken cancellationToken)
    {
        ScenePage page = GetSession(slide.HomePresentation).BuildPage(new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide)), cancellationToken);
        BuiltPages++;
        _last = (slide, page);
        return page;
    }

    // The size that a picture is drawn at counts the scale of its groups, which its own frame does not.
    private static Dictionary<ElementRef, PictureMeasurement> FindPictures(Slide slide, SceneMetrics metrics)
    {
        var pictures = new Dictionary<ElementRef, PictureMeasurement>();
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            if (shape is PictureFrame frame && ElementRef.TryOf(frame, out ElementRef? reference) && metrics.Find(reference) is not null && Measure(frame) is { } picture)
            {
                _ = pictures.TryAdd(reference, picture);
            }
        }

        return pictures;
    }

    private static PictureMeasurement? Measure(PictureFrame frame)
    {
        Blip blip = frame.Fill.Blip;
        ImageReference? reference = blip.Image is { IsDefault: false } raster ? raster : blip.SvgImage;

        // A tile has the size of its image and not that of the frame.
        if (frame.Fill.Mode is TileMode || reference is not { IsDefault: false } used || frame.Presentation?.Images.FindForUse(used) is not { Info: { PixelWidth: > 0, PixelHeight: > 0 } info })
        {
            return null;
        }

        Matrix3x2 transform = SceneComponents.Default.Transforms.GetShapeTransform(frame, out SizeF size);
        RelativeRect fill = (frame.Fill.Mode as StretchMode)?.FillRect ?? RelativeRect.None;
        RelativeRect source = frame.Fill.SourceRect ?? RelativeRect.None;
        double width = size.Width * (double)new Vector2(transform.M11, transform.M12).Length() * (1 - Fraction(fill.Left) - Fraction(fill.Right));
        double height = size.Height * (double)new Vector2(transform.M21, transform.M22).Length() * (1 - Fraction(fill.Top) - Fraction(fill.Bottom));
        double across = info.PixelWidth * (1 - Fraction(source.Left) - Fraction(source.Right));
        double down = info.PixelHeight * (1 - Fraction(source.Top) - Fraction(source.Bottom));
        var destination = new SizeF((float)width, (float)height);
        return destination.IsFinite && width > 0 && height > 0 && across > 0 && down > 0
            ? new PictureMeasurement(destination, Pixels(across), Pixels(down))
            : null;
    }

    private static int Pixels(double count)
    {
        return (int)Math.Clamp(Math.Round(count, MidpointRounding.ToEven), 1, int.MaxValue);
    }

    private static double Fraction(Ratio ratio)
    {
        return (double)ratio.Units / Ratio.UnitsPerWhole;
    }
}

/// <summary>What the scene of a slide tells about it.</summary>
internal sealed class SceneLintSlide
{
    private readonly long _version;
    private readonly SlideStamp _stamp;
    private readonly long? _fontVersion;

    internal SceneLintSlide(ScenePage page, IReadOnlyDictionary<ElementRef, PictureMeasurement> pictures, long version, SlideStamp stamp, long? fontVersion)
    {
        PageSize = page.DisplayList.PageSize;
        Metrics = page.Metrics;
        Opaque = [.. page.Metrics.Elements.Where(static element => element.IsOpaque)];
        Pictures = pictures;
        _version = version;
        _stamp = stamp;
        _fontVersion = fontVersion;
    }

    /// <summary>Gets the size of the page in points.</summary>
    internal SizeF PageSize { get; }

    /// <summary>Gets where the elements are, how their text fits and which of them are opaque.</summary>
    internal SceneMetrics Metrics { get; }

    /// <summary>Gets the elements that hide what is behind their outline, from back to front.</summary>
    internal IReadOnlyList<ElementMetrics> Opaque { get; }

    /// <summary>Gets the size that each picture is drawn at, with the pixels it shows; vector images and tiles are absent.</summary>
    internal IReadOnlyDictionary<ElementRef, PictureMeasurement> Pictures { get; }

    /// <summary>Gets or sets the measurement of the layout rules that was made from this scene.</summary>
    internal SlideMeasurement? Measurement { get; set; }

    /// <summary>Gets or sets the estimate of <see cref="SceneLintContext.GetComplexity"/>.</summary>
    internal SceneComplexity? Complexity { get; set; }

    /// <summary>Gets or sets the result of <see cref="SceneLintContext.GetDrawn"/>.</summary>
    internal IReadOnlySet<string>? Drawn { get; set; }

    // The metrics hold for their version, and with a font version for as long as the stamp of the slide and the fonts stay the same.
    internal bool IsValid(long version, SlideStamp stamp, long? fontVersion)
    {
        return _version == version || (_fontVersion is { } known && known == fontVersion && _stamp == stamp);
    }
}
