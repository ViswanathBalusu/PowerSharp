// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;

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
        _destinations = new DestinationResolver(slides, perPage);
    }

    /// <summary>Gets the number of link annotations written.</summary>
    public int LinkCount { get; private set; }

    /// <summary>Gets the number of outline items written.</summary>
    public int OutlineItemCount { get; private set; }

    /// <summary>Gets the links of a page, which the writer writes with the structure of the page.</summary>
    /// <param name="writer">The document.</param>
    /// <param name="page">The page: its height, its user unit and its link regions in points, y down.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <returns>The links.</returns>
    public IReadOnlyList<PdfPageLink> GetLinks(PdfDocumentWriter writer, in PdfSourcePage page, int pageIndex)
    {
        if (!_options.Links || page.Links is not { Count: > 0 } links)
        {
            return [];
        }

        int slide = _pages[pageIndex].Kind == ScenePageKind.Slide ? _pages[pageIndex].Index : -1;
        float scale = (float)(1 / page.UserUnit);
        float height = page.DisplayList.PageSize.Height;
        var result = new List<PdfPageLink>(links.Count);
        foreach (SceneLinkArea link in links)
        {
            if (!TryGetAction(writer, link.Hyperlink, slide, out PdfLinkAction action))
            {
                continue;
            }

            var quad = new PdfQuad(Map(link.TopLeft), Map(link.TopRight), Map(link.BottomRight), Map(link.BottomLeft));
            if (!(QuadPointsBuilder.Area(quad) > 1e-6))
            {
                Report(DiagnosticDescriptors.LinkRegionWithZeroAreaDropped, slide);
                continue;
            }

            result.Add(new PdfPageLink(quad, action, link.Hyperlink, link.Hyperlink.Tooltip, action.Uri ?? action.Named ?? GetTitle(link.Hyperlink)));
            LinkCount++;
        }

        return result;

        Vector2 Map(Vector2 point)
        {
            return new Vector2(point.X * scale, height - (point.Y * scale));
        }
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
            outlines = OutlineBuilder.Write(objects, items, writer.GetPageObjectNumber, _options.OutlineOpen);
            OutlineItemCount = items.Sum(static item => 1 + item.Children.Count);
        }

        bool isSlideLayout = _pages[0].Kind == ScenePageKind.Slide;
        int labels = 0;
        if (_options.PageLabels)
        {
            bool isHandout = _pages[0].Kind == ScenePageKind.HandoutPage;
            int[] numbers = [.. _pages.Select((page, i) => isHandout ? i + 1 : _presentation.FirstSlideNumber + _slides[i])];
            IReadOnlyList<PageLabelRange> ranges = PageLabelBuilder.Ranges(numbers, isHandout ? HandoutPrefix : null);
            labels = ranges.Count > 0 ? PageLabelBuilder.Write(objects, ranges) : 0;
        }

        int destinations = 0;
        if (_options.NamedDestinations && _slides.Count > 0)
        {
            var named = new List<(uint, int)>(_slides.Count);
            foreach (int index in _slides)
            {
                if (_destinations.TryGetPage(index, out int page))
                {
                    named.Add((_presentation.Slides[index].Id, writer.GetPageObjectNumber(page)));
                }
            }

            destinations = NamedDestinationWriter.Write(objects, named);
        }

        int first = isSlideLayout ? writer.GetPageObjectNumber(0) : 0;
        PdfPageMode mode = _options.PageMode;
        writer.CatalogAdditions = catalog => ViewerSettingsWriter.Apply(
            catalog with { Outlines = outlines, PageLabels = labels, NamedDestinations = destinations }, mode, first);
    }

    private static string GetTitle(Hyperlink link)
    {
        return link.TargetSlide is not { } slide ? ""
            : slide.GetTitle() is { } title && !string.IsNullOrWhiteSpace(title) ? title : slide.Number.ToString(CultureInfo.InvariantCulture);
    }

    private bool TryGetAction(PdfDocumentWriter writer, Hyperlink link, int slide, out PdfLinkAction action)
    {
        action = default;
        if (link.ActionType == HyperlinkActionType.Slide)
        {
            int target = link.TargetSlide is { } to ? _presentation.Slides.IndexOf(to) : -1;
            if (target >= 0 && _destinations.TryGetPage(target, out int page))
            {
                action = new PdfLinkAction(PageObject: writer.GetPageObjectNumber(page));
                return true;
            }

            PdfDiagnostics.ReportDroppedSlideLink(slide, target, _reporter);
            return false;
        }

        // Script links are never written, whatever the options of the scene say.
        LinkMapping mapping = LinkTargetMapper.Map(link, [], allowScriptLinks: false);
        switch (mapping.Target)
        {
            case UriLinkTarget uri when UriActionWriter.ToUri(uri.Uri) is { } encoded:
                action = new PdfLinkAction(Uri: encoded);
                return true;
            case UriLinkTarget:
                Report(DiagnosticDescriptors.LinkWithForbiddenSchemeDropped, slide);
                return false;
            case EmailLinkTarget email:
                action = new PdfLinkAction(Uri: UriActionWriter.ToMailto(email.Address, email.Subject));
                return true;
            case NamedLinkTarget named when DestinationResolver.NamedAction(named.Action) is { } name:
                action = new PdfLinkAction(Named: name);
                return true;
            case NamedLinkTarget:
                Report(DiagnosticDescriptors.EndShowActionHasNoPDF, slide);
                return false;
            default:
                if (mapping.Dropped is not null)
                {
                    Report(DiagnosticDescriptors.LinkWithForbiddenSchemeDropped, slide);
                }

                return false;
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
