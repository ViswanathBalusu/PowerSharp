// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Visual;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Html5;

/// <summary>The animations of an export: what the parts of a page ask while its slides are written.</summary>
internal sealed class Html5Show
{
    private readonly HtmlExportSession _session;
    private readonly Html5ExportOptions _options;
    private readonly IReadOnlyDictionary<Slide, SlideTimeline> _timelines;
    private readonly CancellationToken _ct;
    private readonly List<TimelineSlide> _slides = [];
    private readonly StringBuilder _finalStyles = new();

    // The triggers of the slide that is written.
    private (SlideEntry? Entry, IReadOnlyList<uint> Shapes) _triggers = (null, []);

    /// <summary>Creates the show of an export.</summary>
    public Html5Show(HtmlExportSession session, Html5ExportOptions options, IReadOnlyDictionary<Slide, SlideTimeline> timelines, CancellationToken ct)
    {
        _session = session;
        _options = options;
        _timelines = timelines;
        _ct = ct;
    }

    /// <summary>Gets the data of the player for the slides that were written.</summary>
    public TimelineDocument Document => new(
        TimelineDocument.CurrentVersion,
        new TimelinePlayer(_options.Player.Keyboard, _options.Player.HashNavigation, _options.Player.AutoPlay, _options.Player.Loop, _options.Player.RespectReducedMotion),
        _slides);

    /// <summary>Gets the rules that show each slide in its last state in a page without its script (FR-WEB-160).</summary>
    public string FinalStyles => _finalStyles.ToString();

    /// <summary>Compiles the timelines of a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The timelines, and whether an animation starts or ends inside a paragraph.</returns>
    public static (IReadOnlyDictionary<Slide, SlideTimeline> Timelines, bool HasCharacterRanges) Compile(Presentation presentation, CancellationToken ct)
    {
        var timelines = new Dictionary<Slide, SlideTimeline>();
        bool hasCharacterRanges = false;
        foreach (Slide slide in presentation.Slides)
        {
            ct.ThrowIfCancellationRequested();
            var timeline = SlideTimeline.Compile(slide);
            timelines.Add(slide, timeline);
            hasCharacterRanges |= timeline.HasAnimations && LayerSplitter.GetParts(timeline.Evaluate(default)).Any(part => LayerSplitter.IsInsideParagraph(slide, part));
        }

        return (timelines, hasCharacterRanges);
    }

    /// <summary>Builds the animation of a slide that is written next, and gets the groups of its picture.</summary>
    public SvgLayerPlan? GetLayers(RenderedSlide slide)
    {
        SlideTimeline timeline = _timelines[slide.Entry.Slide];
        SvgLayerPlan? plan = null;
        IReadOnlyList<SlideLayer> layers = [];
        if (timeline.HasAnimations)
        {
            (plan, layers) = LayerSplitter.Split(slide, LayerSplitter.GetParts(timeline.Evaluate(default)));
        }

        SlidePlay play = TimelineBuilder.Build(slide.Entry, timeline, layers, slide.Scene.DisplayList.PageSize, _options.AnimateTransitions, _options.AnimateShapes, _session.Reporter, _ct);
        _slides.Add(play.Data);
        foreach (TimelineInitial look in play.Final)
        {
            WriteFinalStyle(look);
        }

        HashSet<string> used = [.. play.Data.Triggers.Select(static trigger => trigger.Target)];
        _triggers = (slide.Entry, [.. timeline.TriggerShapes.Where(shape => used.Contains(TimelineBuilder.GetTriggerId(slide.Entry.Position, shape)))]);
        return plan;
    }

    /// <summary>Writes a button over each shape that starts something (FR-WEB-166). They are hidden until the player runs.</summary>
    public void WriteTriggers(HtmlWriter writer, RenderedSlide slide)
    {
        if (!ReferenceEquals(_triggers.Entry, slide.Entry))
        {
            return;
        }

        SizeF page = slide.Scene.DisplayList.PageSize;
        foreach (uint id in _triggers.Shapes)
        {
            if (slide.Entry.Slide.Shapes.FindById(id) is not { } shape)
            {
                continue;
            }

            Rect2D frame = shape.GetSlideBounds();
            var place = new LinkOverlay(
                frame.Left.ToPoints() / page.Width,
                frame.Top.ToPoints() / page.Height,
                frame.Width.ToPoints() / page.Width,
                frame.Height.ToPoints() / page.Height,
                string.Empty,
                string.Empty,
                null,
                ContinuesPrevious: false);
            string name = HtmlExportSession.OneLine(shape.GetAccessibleName());
            _ = writer.StartElement("button").Attribute("type", "button").Attribute("class", "ps-trigger").Attribute("id", TimelineBuilder.GetTriggerId(slide.Entry.Position, id));
            _ = writer.Attribute("aria-label", name.Length == 0 ? "Start animation" : name).BooleanAttribute("hidden");
            _session.WriteStyleAttribute(writer, LinkOverlayWriter.GetPosition(place));
            _ = writer.EndElement();
        }
    }

    // The names and values are made by the export, never by the deck.
    private void WriteFinalStyle(TimelineInitial look)
    {
        string layer = $"[data-layer=\"{look.Target}\"]";
        if (look.On is null)
        {
            string property = look.Property == "clipPath" ? "clip-path" : look.Property;
            _ = _finalStyles.Append(layer).Append('{').Append(property).Append(':').Append(look.V).Append("}\n");
            return;
        }

        const string Drawn = ":is(path,rect,text,tspan,use,circle,ellipse,polygon,line)";
        string painted = look.Property == "stroke" ? "[stroke]:not([stroke=none])" : ":not([fill=none])";
        string selector = look.On == "text"
            ? $"{layer}[data-text] {Drawn}{painted},{layer} [data-text] {Drawn}{painted}"
            : $"{layer}:not([data-text]) {Drawn}{painted}:not([data-text] *)";
        _ = _finalStyles.Append(selector).Append('{').Append(look.Property).Append(':').Append(look.V).Append("}\n");
    }
}
