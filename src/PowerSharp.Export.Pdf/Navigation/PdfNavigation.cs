// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>The links, outline, page labels and viewer settings of one export (S27.12, S27.13).</summary>
internal sealed class PdfNavigation
{
    private const string HandoutPrefix = "Handout ";

    private readonly Presentation _presentation;
    private readonly IReadOnlyList<PageRef> _pages;
    private readonly IReadOnlyList<int> _slides;
    private readonly PdfNavigationOptions _options;
    private readonly DiagnosticsReporter _reporter;
    private readonly DestinationResolver _destinations;

    /// <summary>Initializes the navigation of an export.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="pages">The pages of the export.</param>
    /// <param name="slides">The zero-based indices of the exported slides.</param>
    /// <param name="options">The options.</param>
    /// <param name="reporter">The reporter.</param>
    public PdfNavigation(Presentation presentation, IReadOnlyList<PageRef> pages, IReadOnlyList<int> slides, PdfNavigationOptions options, DiagnosticsReporter reporter)
    {
        _presentation = presentation;
        _pages = pages;
        _slides = slides;
        _options = options;
        _reporter = reporter;
        int handouts = pages.Count > 0 && pages[0].Kind == ScenePageKind.HandoutPage ? pages.Count : 0;

        // Handout pages are filled in order, so the slots of a page follow from the number of pages and slides.
        int perPage = handouts == 0 ? 1 : (slides.Count + handouts - 1) / handouts;
        // Long notes can take several pages.
        _destinations = new DestinationResolver(handouts == 0 ? [.. pages.Select(static page => page.Index)] : slides, perPage);
    }

    /// <summary>Gets the number of link annotations written.</summary>
    public int LinkCount { get; private set; }

    /// <summary>Gets the number of outline items written.</summary>
    public int OutlineItemCount { get; private set; }

    /// <summary>Gets the links of a page, which the writer writes with the structure of the page.</summary>
    /// <param name="writer">The document.</param>
    /// <param name="page">The page, with its links in the display list.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <returns>The links.</returns>
    public IReadOnlyList<PdfPageLink> GetLinks(PdfDocumentWriter writer, in PdfSourcePage page, int pageIndex)
    {
        // A link of a tagged file has a structure element, which only the last page of a slide has.
        if (!_options.Links || (writer.Structure is not null && _pages[pageIndex].IsBeforeLastStep))
        {
            return [];
        }

        int slide = _pages[pageIndex].Kind == ScenePageKind.HandoutPage ? -1 : _pages[pageIndex].Index;
        foreach (DroppedLink link in page.DroppedLinks ?? [])
        {
            ReportDropped(link, slide);
        }

        float height = page.DisplayList.PageSize.Height;
        var result = new List<PdfPageLink>();
        foreach (LinkRegion link in LinkRegions.Of(page.DisplayList))
        {
            if (!TryGetAction(writer, link.Target, slide, out PdfLinkAction action))
            {
                continue;
            }

            foreach (LinkQuad place in link.GetQuads())
            {
                var quad = new PdfQuad(Map(place.TopLeft), Map(place.TopRight), Map(place.BottomRight), Map(place.BottomLeft));
                if (!(QuadPointsBuilder.Area(quad) > 1e-6))
                {
                    Report(DiagnosticDescriptors.LinkRegionWithZeroAreaDropped, slide);
                    continue;
                }

                result.Add(new PdfPageLink(quad, action, link.Target, link.Target.ScreenTip, action.Uri ?? action.Named ?? GetTitle(link.Target.PageIndex!.Value)));
                LinkCount++;
            }
        }

        return result;

        Vector2 Map(Vector2 point)
        {
            return new Vector2(point.X, height - point.Y);
        }
    }

    /// <summary>Gives the writer the transition of the next page (FR-PDF-264); only the pages that show one slide as such have one.</summary>
    /// <param name="writer">The document.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    public void SetTransition(PdfDocumentWriter writer, int pageIndex)
    {
        PageRef page = _pages[pageIndex];
        if (!_options.PageTransitions || page.Kind != ScenePageKind.Slide)
        {
            return;
        }

        EffectiveTransition transition = _presentation.Slides[page.Index].GetEffectiveTransition();

        // The first page of a slide comes in with the transition, and the last one leaves.
        writer.NextPageTransition = page.IsAfterFirstStep ? null : PageTransitionWriter.Map(transition);
        writer.NextPageAdvanceAfter = page.IsBeforeLastStep ? null : transition.AdvanceAfter?.TotalSeconds;
    }

    /// <summary>Writes the outline, the labels and the named destinations, and tells the writer what the catalog says about them.</summary>
    /// <param name="writer">The document, with all its pages written.</param>
    public void Finish(PdfDocumentWriter writer)
    {
        PdfObjectWriter objects = writer.Objects;
        int outlines = 0;
        IReadOnlyList<OutlineItem> items = OutlineBuilder.Build(_presentation, _slides, _destinations, _options.Outlines, _options.OutlineFallbackTitle);
        if (items.Count > 0)
        {
            outlines = OutlineBuilder.Write(objects, items, page => GetDestination(writer, page), _options.OutlineOpen);
            OutlineItemCount = items.Sum(static item => 1 + item.Children.Count);
        }

        bool isSlideLayout = _pages[0].Kind == ScenePageKind.Slide;
        int labels = 0;
        if (_options.PageLabels)
        {
            bool isHandout = _pages[0].Kind == ScenePageKind.HandoutPage;
            int[] numbers = [.. _pages.Select((page, i) => isHandout ? i + 1 : _presentation.FirstSlideNumber + page.Index)];
            IReadOnlyList<PageLabelRange> ranges = PageLabelBuilder.Ranges(numbers, isHandout ? HandoutPrefix : null);
            labels = ranges.Count > 0 ? PageLabelBuilder.Write(objects, ranges) : 0;
        }

        int destinations = 0;
        if (_options.NamedDestinations && _slides.Count > 0)
        {
            var named = new List<(uint, PageDestination)>(_slides.Count);
            foreach (int index in _slides)
            {
                if (_destinations.TryGetPage(index, out int page))
                {
                    named.Add((_presentation.Slides[index].Id, GetDestination(writer, page)));
                }
            }

            destinations = NamedDestinationWriter.Write(objects, named);
        }

        PageDestination first = isSlideLayout ? GetDestination(writer, 0) : default;
        PdfPageMode mode = _options.PageMode;
        writer.CatalogAdditions = catalog => ViewerSettingsWriter.Apply(
            catalog with { Outlines = outlines, PageLabels = labels, NamedDestinations = destinations }, mode, first);
    }

    // The page, and the element of its slide: a page before the last build step is an artifact, and the last page of the slide has the content.
    private PageDestination GetDestination(PdfDocumentWriter writer, int pageIndex)
    {
        int content = pageIndex;
        while (_pages[content].IsBeforeLastStep && content + 1 < _pages.Count)
        {
            content++;
        }

        return writer.GetDestination(pageIndex, content);
    }

    // The title of the slide of a page, or its number; a handout page shows several slides.
    private string GetTitle(int pageIndex)
    {
        PageRef page = _pages[pageIndex];
        if (page.Kind == ScenePageKind.HandoutPage)
        {
            return HandoutPrefix + (pageIndex + 1).ToString(CultureInfo.InvariantCulture);
        }

        Slide slide = _presentation.Slides[page.Index];
        return slide.GetTitle() is { } title && !string.IsNullOrWhiteSpace(title) ? title : slide.Number.ToString(CultureInfo.InvariantCulture);
    }

    private bool TryGetAction(PdfDocumentWriter writer, LinkTarget target, int slide, out PdfLinkAction action)
    {
        action = default;
        switch (target.Kind)
        {
            case LinkTargetKind.Page:
                action = new PdfLinkAction(Destination: GetDestination(writer, target.PageIndex!.Value));
                return true;

            // Script links are never written, whatever the options of the scene say.
            case LinkTargetKind.Uri when UriActionWriter.ToUri(target.Uri!) is { } encoded:
                action = new PdfLinkAction(Uri: encoded);
                return true;
            case LinkTargetKind.Uri:
                Report(DiagnosticDescriptors.LinkWithForbiddenSchemeDropped, slide);
                return false;
            case LinkTargetKind.Email:
                action = new PdfLinkAction(Uri: UriActionWriter.ToMailto(target.EmailAddress!, target.EmailSubject));
                return true;
            default:
                if (DestinationResolver.GetNamedAction(target.Action!.Value) is { } name)
                {
                    action = new PdfLinkAction(Named: name);
                    return true;
                }

                Report(DiagnosticDescriptors.EndShowActionHasNoPDF, slide);
                return false;
        }
    }

    private void ReportDropped(DroppedLink link, int slide)
    {
        if (link.Hyperlink.ActionType == HyperlinkActionType.Slide)
        {
            PdfDiagnostics.ReportDroppedSlideLink(slide, link.Hyperlink.TargetSlide is { } to ? _presentation.Slides.IndexOf(to) : -1, _reporter);
        }
        else
        {
            Report(DiagnosticDescriptors.LinkWithForbiddenSchemeDropped, slide);
        }
    }

    // Once per slide: these messages have no arguments.
    private void Report(DiagnosticDescriptor descriptor, int slide)
    {
        if (_reporter.IsEnabled(descriptor))
        {
            string key = descriptor.Code + "|" + slide.ToString(CultureInfo.InvariantCulture);
            _reporter.Report(descriptor, new DiagnosticLocation(SlideIndex: slide >= 0 ? slide : null), [], key);
        }
    }
}
