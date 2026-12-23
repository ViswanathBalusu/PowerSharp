// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.Graphics.Tags;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Visual;

/// <summary>An area of a slide that is a link.</summary>
/// <param name="Left">The left side of its bounds as a fraction of the slide width.</param>
/// <param name="Top">The top side as a fraction of the slide height.</param>
/// <param name="Width">The width as a fraction of the slide width.</param>
/// <param name="Height">The height as a fraction of the slide height.</param>
/// <param name="Href">The address, which the URL policy allows.</param>
/// <param name="Name">The accessible name.</param>
/// <param name="ScreenTip">The screen tip, or <see langword="null"/>.</param>
/// <param name="ContinuesPrevious">Whether it is a further area of the link before it: another line of the same text.</param>
internal readonly record struct LinkOverlay(double Left, double Top, double Width, double Height, string Href, string Name, string? ScreenTip, bool ContinuesPrevious)
{
    /// <summary>Gets the ref of the shape that has the link, or <see langword="null"/> when it is not known.</summary>
    public string? Shape { get; init; }

    /// <summary>Gets what the link does in a page with a player (FR-WEB-180), or <see langword="null"/> when it goes to its address.</summary>
    public string? Action { get; init; }
}

/// <summary>
/// The links of an export: where a page is, where a hyperlink goes and which areas of a slide are links.
/// </summary>
internal sealed class PageLinks
{
    private readonly HtmlExportSession _session;
    private readonly IReadOnlyList<PageRef> _pages;
    private readonly OutputPages _output;

    /// <summary>Creates the links of an export.</summary>
    /// <param name="session">The export.</param>
    /// <param name="pages">Its pages.</param>
    public PageLinks(HtmlExportSession session, IReadOnlyList<PageRef> pages)
    {
        _session = session;
        _pages = pages;
        _output = session.Svg.Session.GetOutput(pages);
    }

    /// <summary>Gets the address of an exported slide (SR-WEB-005).</summary>
    /// <param name="pageIndex">Its place among the exported slides.</param>
    /// <returns><c>#slide-3</c>, or <c>slide-3.html</c> when each slide has a page.</returns>
    public string GetPageHref(int pageIndex)
    {
        string anchor = _session.Slides[pageIndex].Anchor;
        return _session.Options.Layout == HtmlLayout.SlidePerFile ? anchor + ".html" : "#" + anchor;
    }

    /// <summary>Gets the address that a hyperlink goes to.</summary>
    /// <param name="link">The hyperlink.</param>
    /// <param name="pageIndex">The place of the slide that it is on.</param>
    /// <param name="reference">The ref of its element, for diagnostics.</param>
    /// <returns>The address, or <see langword="null"/> when nothing is written: a program, a macro, a slide that is not exported, a step past the first or last slide, a refused scheme.</returns>
    public string? GetHref(Hyperlink link, int pageIndex, string? reference)
    {
        return LinkTargetMapper.MapLink(link, _output, allowScriptLinks: false).Target is { } target ? GetHref(target, pageIndex, reference) : null;
    }

    /// <summary>Gets the link areas of a slide in drawing order (spec 30 section 6.6).</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The areas that have an address and lie on the slide. A rotated area is its bounding box.</returns>
    public IReadOnlyList<LinkOverlay> GetOverlays(RenderedSlide slide)
    {
        var overlays = new List<LinkOverlay>();
        double width = slide.Scene.DisplayList.PageSize.Width;
        double height = slide.Scene.DisplayList.PageSize.Height;
        LinkTarget? previous = null;
        var names = new LinkNames(slide.Entry.Slide, _output);
        foreach (LinkRegion region in LinkRegions.Of(slide.Scene.DisplayList))
        {
            LinkTarget target = region.Target;
            string? name = names.Find(region);
            if (GetHref(target, slide.Entry.PageIndex, slide.Entry.Reference) is not { } href)
            {
                continue;
            }

            string? tip = string.IsNullOrWhiteSpace(target.ScreenTip) ? null : HtmlExportSession.OneLine(target.ScreenTip);
            foreach (LinkQuad area in region.GetQuads())
            {
                var low = Vector2.Min(Vector2.Min(area.TopLeft, area.TopRight), Vector2.Min(area.BottomLeft, area.BottomRight));
                var high = Vector2.Max(Vector2.Max(area.TopLeft, area.TopRight), Vector2.Max(area.BottomLeft, area.BottomRight));
                double left = Clamp(low.X / width);
                double right = Clamp(high.X / width);
                double top = Clamp(low.Y / height);
                double bottom = Clamp(high.Y / height);
                if (!(right > left && bottom > top))
                {
                    continue;
                }

                overlays.Add(new LinkOverlay(left, top, right - left, bottom - top, href, name ?? tip ?? href, tip, ReferenceEquals(previous, target)) { Shape = GetShape(region.ElementRef), Action = GetAction(target) });
                previous = target;
            }
        }

        return overlays;
    }

    private string? GetHref(LinkTarget target, int pageIndex, string? reference)
    {
        int last = _pages.Count - 1;
        return target switch
        {
            { Kind: LinkTargetKind.Uri } => UrlPolicy.Filter(target.Uri!, UrlUse.Link, _session.Reporter, reference),
            { Kind: LinkTargetKind.Page } => GetPageHref(target.PageIndex!.Value),
            { Kind: LinkTargetKind.Email } => UrlPolicy.Filter(GetMailAddress(target), UrlUse.Link, _session.Reporter, reference),
            { Action: NamedAction.FirstPage } => GetPageHref(0),
            { Action: NamedAction.LastPage } => GetPageHref(last),
            { Action: NamedAction.NextPage } when pageIndex < last => GetPageHref(pageIndex + 1),
            { Action: NamedAction.PreviousPage } when pageIndex > 0 => GetPageHref(pageIndex - 1),

            // A step on the first or last slide still moves the player.
            { Action: NamedAction.NextPage or NamedAction.PreviousPage } when _session.Player is not null => GetPageHref(pageIndex),
            { Action: NamedAction.EndShow } when _session.Player is not null => GetPageHref(last),
            _ => null,
        };
    }

    private string? GetAction(LinkTarget target)
    {
        return _session.Player is null ? null : target.Action switch
        {
            NamedAction.NextPage => "next",
            NamedAction.PreviousPage => "previous",
            NamedAction.FirstPage => "first",
            NamedAction.LastPage => "last",
            NamedAction.EndShow => "end",
            _ => null,
        };
    }

    // A region of text names the run in the shape.
    private static string? GetShape(string? reference)
    {
        int text = reference?.IndexOf("/text", StringComparison.Ordinal) ?? -1;
        return text < 0 ? reference : reference![..text];
    }

    private static double Clamp(double value)
    {
        return double.IsNaN(value) ? 0d : Math.Clamp(value, 0d, 1d);
    }

    private static string GetMailAddress(LinkTarget email)
    {
        string address = "mailto:" + Uri.EscapeDataString(email.EmailAddress!).Replace("%40", "@", StringComparison.Ordinal).Replace("%2C", ",", StringComparison.Ordinal);
        return string.IsNullOrEmpty(email.EmailSubject) ? address : address + "?subject=" + Uri.EscapeDataString(email.EmailSubject);
    }

    /// <summary>
    /// Finds the names of the links of a slide: the text of the link, or the name of the shape. A region names the shape that it belongs to; when the shape has several links
    /// with one target, they come in the order in which they are drawn.
    /// </summary>
    private sealed class LinkNames(Slide slide, OutputPages output)
    {
        private readonly Dictionary<LinkTarget, string?> _found = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<string> _used = [];
        private Dictionary<string, Shape>? _shapes;

        public string? Find(LinkRegion region)
        {
            if (_found.TryGetValue(region.Target, out string? known))
            {
                return known;
            }

            string? name = null;
            if (GetShape(region.ElementRef) is { } reference && (_shapes ??= FindShapes()).TryGetValue(reference, out Shape? shape))
            {
                int index = 0;
                foreach ((Hyperlink link, string text) in GetNames(shape))
                {
                    if (region.Target.Equals(LinkTargetMapper.MapLink(link, output, allowScriptLinks: false).Target))
                    {
                        name = text;
                        if (_used.Add(FormattableString.Invariant($"{reference} {index}")))
                        {
                            break;
                        }
                    }

                    index++;
                }
            }

            name = string.IsNullOrWhiteSpace(name) ? null : HtmlExportSession.OneLine(name);
            _found.Add(region.Target, name);
            return name;
        }

        private static IEnumerable<(Hyperlink Link, string Name)> GetNames(Shape shape)
        {
            foreach (HyperlinkRange range in SemanticTextWriter.GetTexts(shape).SelectMany(static text => text.Paragraphs).SelectMany(static paragraph => paragraph.GetHyperlinkRanges()))
            {
                if (range.Click is { } text)
                {
                    yield return (text, range.Text);
                }
            }

            if (shape.ClickAction is { } click)
            {
                yield return (click, shape.GetAccessibleName());
            }
        }

        private Dictionary<string, Shape> FindShapes()
        {
            var shapes = new Dictionary<string, Shape>(StringComparer.Ordinal);
            IEnumerable<SlideBase> owners = new SlideBase?[] { slide, slide.Layout, slide.Layout?.Master }.OfType<SlideBase>();
            foreach (SlideBase owner in owners)
            {
                Add(owner.Shapes.Shapes);
            }

            return shapes;

            void Add(IEnumerable<Shape> level)
            {
                foreach (Shape shape in level)
                {
                    if (ElementRef.TryOf(shape, out ElementRef? reference))
                    {
                        _ = shapes.TryAdd(reference.ToString(), shape);
                    }

                    if (shape is GroupShape group)
                    {
                        Add(group.Shapes);
                    }
                }
            }
        }
    }
}
