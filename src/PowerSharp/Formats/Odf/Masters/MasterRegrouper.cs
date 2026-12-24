// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Masters;

/// <summary>
/// Turns the master pages of a document into masters: each one is a master of its own (FR-ODP-090), except the pages that PowerSharp marked, which become
/// one master for each <c>ps:master-id</c> with one layout for each page (FR-ODP-089).
/// </summary>
/// <remarks>
/// A marked page holds the shapes of the master, those of the layout (<c>ps:layout-shape</c>) and the placeholders of the layout. The shapes of the master are
/// the same on every page that shows them, so they are taken from the first one, and a page without them belongs to a layout that hides them. ODF has no place
/// for the placeholders of the master itself: the first page of a master keeps them in <c>ps:master-shapes</c>. A master without that element gets the first
/// title, outline, date, footer and slide number of its layouts, at their place there.
/// </remarks>
internal sealed class MasterRegrouper
{
    private const uint BodyIndex = 1;
    private const uint DateTimeIndex = 2;
    private const uint FooterIndex = 3;
    private const uint SlideNumberIndex = 4;

    private readonly OdfReadContext _document;

    /// <summary>Initializes the regrouper.</summary>
    /// <param name="document">The context of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public MasterRegrouper(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
    }

    /// <summary>Makes the masters, and the layouts of marked pages, and attaches them to the presentation in document order.</summary>
    /// <param name="pages">The master pages; each gets its <see cref="OdfMasterPage.Master"/>, and a marked one its <see cref="OdfMasterPage.Layout"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is <see langword="null"/>.</exception>
    public void Build(IReadOnlyList<OdfMasterPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var groups = new List<List<OdfMasterPage>>();
        var byId = new Dictionary<uint, List<OdfMasterPage>>();
        var layoutIds = new HashSet<uint>();
        foreach (OdfMasterPage page in pages)
        {
            // Two pages with the same layout ID are not what the writer makes, so the second one stands alone.
            if (_document.Options.UseRoundTripMarkers && page.MasterId is { } masterId && page.LayoutId is { } layoutId && layoutIds.Add(layoutId))
            {
                if (!byId.TryGetValue(masterId, out List<OdfMasterPage>? group))
                {
                    group = [];
                    byId.Add(masterId, group);
                    groups.Add(group);
                }

                group.Add(page);
            }
            else
            {
                groups.Add([page]);
            }
        }

        var masters = new List<SlideMaster>(groups.Count);
        var withIds = new List<SlideBase>();
        var withoutIds = new List<SlideBase>();
        var layouts = new List<(SlideMaster Master, SlideLayout Layout)>();
        foreach (List<OdfMasterPage> group in groups)
        {
            var master = new SlideMaster(_document.Presentation);
            masters.Add(master);
            bool marked = group.Count > 1 || (byId.TryGetValue(group[0].MasterId ?? 0, out List<OdfMasterPage>? own) && ReferenceEquals(own, group));
            if (marked)
            {
                master.PageId = group[0].MasterId!.Value;
                withIds.Add(master);
            }
            else
            {
                withoutIds.Add(master);
            }

            foreach (OdfMasterPage page in group)
            {
                page.Master = master;
                if (marked)
                {
                    page.Layout = new SlideLayout(_document.Presentation) { PageId = page.LayoutId!.Value };
                    withIds.Add(page.Layout);
                    layouts.Add((master, page.Layout));
                }
            }
        }

        foreach (PageIdRepair repair in _document.Presentation.PageIds.ReserveFileIds(withIds))
        {
            _document.Scope.Diagnostics.Report(DiagnosticDescriptors.MasterLayoutIdRepaired, null, default, "styles.xml");
        }

        foreach (SlideBase page in withoutIds)
        {
            _ = _document.Presentation.PageIds.AssignNewId(page);
        }

        _document.Presentation.Masters.AttachRangeAt(_document.Presentation.Masters.Count, masters);
        foreach ((SlideMaster master, SlideLayout layout) in layouts)
        {
            master.Layouts.AttachLast(layout);
        }

        foreach (List<OdfMasterPage> group in groups)
        {
            if (group[0].Layout is null)
            {
                FillMaster(group[0]);
            }
            else
            {
                FillGroup(group);
            }
        }
    }

    // A master page that is a master: every shape on it is one of the master.
    private void FillMaster(OdfMasterPage page)
    {
        SlideMaster master = page.Master!;
        Describe(master, page, page.DisplayName);
        var taken = new HashSet<PlaceholderType>();
        foreach (OdfDrawingItem item in page.Items)
        {
            if (item.Placeholder is { } frame)
            {
                // A master has one placeholder of each of its five types; anything else is drawn as the shape it is.
                PlaceholderType type = frame.Type;
                if (IndexOf(type) is { } index && taken.Add(type))
                {
                    item.Shape.Placeholder = new Placeholder(type, index == 0 ? null : index);
                }
                else
                {
                    item.Shape.Placeholder = null;
                    PlaceholderReader.ReportUnmatched(_document.Scope, frame.Class, frame.Location);
                }
            }

            OdfLayoutSynthesis.Attach(master, item.Shape);
        }
    }

    private static void FillGroup(List<OdfMasterPage> group)
    {
        SlideMaster master = group[0].Master!;
        Describe(master, group[0], group[0].MasterMarkerName ?? group[0].DisplayName);

        OdfMasterPage? shown = group.Find(static page => page.Items.Exists(IsMasterShape));
        OdfMasterPage? keeper = group.Find(static page => page.MasterItems is not null);
        var shapes = new List<OdfDrawingItem>(shown?.Items.FindAll(IsMasterShape) ?? []);
        foreach (OdfDrawingItem item in keeper?.MasterItems ?? [])
        {
            item.Shape.Placeholder = item.Marker;
            shapes.Add(item);
        }

        foreach (OdfDrawingItem item in InOrder(shapes))
        {
            OdfLayoutSynthesis.Attach(master, item.Shape);
        }

        if (keeper is null)
        {
            AddMasterPlaceholders(master, group);
        }

        foreach (OdfMasterPage page in group)
        {
            SlideLayout layout = page.Layout!;
            layout.Name = page.LayoutMarkerName ?? page.DisplayName;
            if (shown is not null && !page.Items.Exists(IsMasterShape))
            {
                layout.ShowMasterShapes = false;
            }

            if (page.Background is { } fill && !fill.Equals(group[0].Background))
            {
                layout.Background.Properties = new BackgroundProperties(fill);
            }

            FillLayout(layout, page);
        }
    }

    private static void FillLayout(SlideLayout layout, OdfMasterPage page)
    {
        var listed = new List<AutoLayoutPlaceholder>();
        foreach (OdfDrawingItem item in page.Items)
        {
            if (item.Placeholder is { } frame)
            {
                listed.Add(new AutoLayoutPlaceholder(OdfPlaceholderMap.NormalizeObject(frame.Class, out _), frame.Bounds ?? default));
            }
        }

        AutoLayoutEntry row = OdfLayoutSynthesis.SetType(layout, listed);
        if (page.LayoutTypeToken is { } token)
        {
            layout.SetLayoutTypeFromToken(token);
        }

        uint index = 1;
        foreach (OdfDrawingItem item in InOrder(page.Items))
        {
            if (item.Marker is { } marker)
            {
                item.Shape.Placeholder = marker;
            }
            else if (item.Placeholder is { } frame)
            {
                PlaceholderType type = frame.Type;
                if (type == PlaceholderType.Title && row.Id == OdfAutoLayoutTable.Title)
                {
                    type = PlaceholderType.CenteredTitle;
                }

                item.Shape.Placeholder = new Placeholder(type, type switch
                {
                    PlaceholderType.Title or PlaceholderType.CenteredTitle => null,
                    PlaceholderType.DateTime => 10,
                    PlaceholderType.Footer => 11,
                    PlaceholderType.SlideNumber => 12,
                    _ => index is >= 10 and <= 12 ? (index = 13) : index,
                });
                if (type is not (PlaceholderType.Title or PlaceholderType.CenteredTitle or PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber))
                {
                    index++;
                }

                if (item.Shape is AutoShape shape)
                {
                    OdfLayoutSynthesis.ApplySubtitleStyle(shape, page);
                }
            }
            else if (!item.IsLayoutShape)
            {
                continue;
            }

            OdfLayoutSynthesis.Attach(layout, item.Shape);
        }
    }

    // The items by their place on the page that they come from, when every one of them says it.
    private static IEnumerable<OdfDrawingItem> InOrder(List<OdfDrawingItem> items)
    {
        return items.TrueForAll(static item => item.Order is not null) ? items.OrderBy(static item => item.Order) : items;
    }

    private static void AddMasterPlaceholders(SlideMaster master, List<OdfMasterPage> group)
    {
        foreach (PlaceholderType type in (ReadOnlySpan<PlaceholderType>)
            [PlaceholderType.Title, PlaceholderType.Body, PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber])
        {
            foreach (OdfMasterPage page in group)
            {
                OdfDrawingItem? source = page.Items.Find(item => item.Placeholder?.Type == type);
                if (source?.Placeholder?.Bounds is not { } bounds)
                {
                    continue;
                }

                uint index = IndexOf(type)!.Value;
                AutoShape shape = OdfLayoutSynthesis.CreatePlaceholder(new Placeholder(type, index == 0 ? null : index), bounds);
                OdfLayoutSynthesis.Attach(master, shape);
                if (index >= DateTimeIndex)
                {
                    HeaderFooterItems.CopyText(source.Shape, shape);
                }

                break;
            }
        }
    }

    private static void Describe(SlideMaster master, OdfMasterPage page, string name)
    {
        if (name.Length > 0)
        {
            master.Name = name;
        }

        if (page.TextStyles is { } styles)
        {
            master.TextStyles.Title.CopyFrom(styles.Title, null);
            master.TextStyles.Body.CopyFrom(styles.Body, null);
            master.TextStyles.Other.CopyFrom(styles.Other, null);
        }

        if (page.Background is { } fill)
        {
            master.Background.Properties = new BackgroundProperties(fill);
        }

        foreach (PreservedPayload payload in page.Extras.Preserved)
        {
            master.Preserved.Add(payload);
        }
    }

    private static bool IsMasterShape(OdfDrawingItem item)
    {
        return item.Placeholder is null && item.Marker is null && !item.IsLayoutShape;
    }

    // The index of a placeholder on a master, 0 for the title, which has none; null for a type that a master does not hold.
    private static uint? IndexOf(PlaceholderType type)
    {
        return type switch
        {
            PlaceholderType.Title => 0,
            PlaceholderType.Body => BodyIndex,
            PlaceholderType.DateTime => DateTimeIndex,
            PlaceholderType.Footer => FooterIndex,
            PlaceholderType.SlideNumber => SlideNumberIndex,
            _ => null,
        };
    }
}
