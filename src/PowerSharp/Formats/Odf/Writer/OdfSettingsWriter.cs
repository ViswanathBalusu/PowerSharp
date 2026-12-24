// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>A guide of the slide view: a vertical or horizontal line at a position from the top-left corner of the page (FR-ODP-326).</summary>
/// <param name="IsVertical"><see langword="true"/> for a vertical guide (a position along the width), <see langword="false"/> for a horizontal one.</param>
/// <param name="Position">The distance from the left edge (vertical) or top edge (horizontal) of the page.</param>
internal sealed record OdfGuide(bool IsVertical, Length Position);

/// <summary>The view settings of <c>settings.xml</c> (FR-ODP-326): what the editor shows of the slide view. A member that is <see langword="null"/> is not written.</summary>
/// <param name="VisibleArea">The visible area of the page.</param>
/// <param name="GridVisible">Whether the grid shows.</param>
/// <param name="SnapToGrid">Whether shapes snap to the grid.</param>
/// <param name="SnapToGuides">Whether shapes snap to the guides.</param>
/// <param name="SnapToPageMargins">Whether shapes snap to the page margins.</param>
/// <param name="SnapToObjectFrame">Whether shapes snap to the frames of other shapes.</param>
/// <param name="SnapToObjectPoints">Whether shapes snap to the points of other shapes.</param>
/// <param name="GridSpacing">The resolution of the grid.</param>
/// <param name="ZoomPercent">The zoom of the view in percent.</param>
/// <param name="SelectedPageIndex">The position of the selected page, counted from 0.</param>
/// <param name="Guides">The guides of the slide view.</param>
internal sealed record OdfViewSettings(
    Rect2D? VisibleArea = null,
    bool? GridVisible = null,
    bool? SnapToGrid = null,
    bool? SnapToGuides = null,
    bool? SnapToPageMargins = null,
    bool? SnapToObjectFrame = null,
    bool? SnapToObjectPoints = null,
    Size2D? GridSpacing = null,
    int? ZoomPercent = null,
    int? SelectedPageIndex = null,
    IReadOnlyList<OdfGuide>? Guides = null);

/// <summary>The kind of a node of the <c>config:</c> tree of <c>settings.xml</c>.</summary>
internal enum OdfConfigKind
{
    /// <summary><c>config:config-item</c>: a name, a type and a value.</summary>
    Item = 0,

    /// <summary><c>config:config-item-set</c>: a named set of nodes.</summary>
    Set,

    /// <summary><c>config:config-item-map-indexed</c>: a named list of entries.</summary>
    MapIndexed,

    /// <summary><c>config:config-item-map-named</c>: a named map of named entries.</summary>
    MapNamed,

    /// <summary><c>config:config-item-map-entry</c>: an entry (named in a named map) with nodes.</summary>
    MapEntry,
}

/// <summary>A node of the <c>config:</c> tree: how the setting items that the model has no equivalent for are kept and written back (FR-ODP-326, PS2329).</summary>
/// <param name="Kind">The kind of the node.</param>
/// <param name="Name">The <c>config:name</c>; <see langword="null"/> for an entry of an indexed map.</param>
/// <param name="Type">The <c>config:type</c> of an item (<c>boolean</c>, <c>short</c>, <c>int</c>, <c>long</c>, <c>double</c>, <c>string</c>, <c>datetime</c>, <c>base64Binary</c>).</param>
/// <param name="Value">The text of an item.</param>
/// <param name="Children">The children of a set, a map or an entry.</param>
internal sealed record OdfConfigNode(OdfConfigKind Kind, string? Name, string? Type = null, string? Value = null, IReadOnlyList<OdfConfigNode>? Children = null)
{
    /// <summary>Creates an item.</summary>
    /// <param name="name">The name.</param>
    /// <param name="type">The type.</param>
    /// <param name="value">The value text.</param>
    /// <returns>The node.</returns>
    public static OdfConfigNode Item(string name, string type, string value)
    {
        return new OdfConfigNode(OdfConfigKind.Item, name, type, value);
    }

    /// <summary>Creates a set.</summary>
    /// <param name="name">The name.</param>
    /// <param name="children">The nodes of the set.</param>
    /// <returns>The node.</returns>
    public static OdfConfigNode Set(string name, params OdfConfigNode[] children)
    {
        return new OdfConfigNode(OdfConfigKind.Set, name, Children: children);
    }
}

/// <summary>A custom show as <c>presentation:show</c> is written from it (FR-ODP-328): a name and the names of the pages it shows, in order.</summary>
/// <param name="Name">The name of the show.</param>
/// <param name="PageNames">The <c>draw:name</c> of each page, as <see cref="PageEntry.Name"/> gives them.</param>
internal sealed record OdfCustomShow(string Name, IReadOnlyList<string> PageNames)
{
    /// <summary>Makes the custom show of the model, naming its slides by the pages that were written for the slides of the deck.</summary>
    /// <param name="show">The custom show.</param>
    /// <param name="slides">The slides of the deck in order.</param>
    /// <param name="pageNames">The names of the pages of those slides, in the same order (<see cref="PageWriter.PlanNames"/>).</param>
    /// <returns>The custom show; a slide that is not in <paramref name="slides"/> is left out.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slides"/> and <paramref name="pageNames"/> differ in length.</exception>
    public static OdfCustomShow From(CustomShow show, IReadOnlyList<Slide> slides, IReadOnlyList<string> pageNames)
    {
        ArgumentNullException.ThrowIfNull(show);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(pageNames);
        if (slides.Count != pageNames.Count)
        {
            throw new ArgumentException("Every slide has one page name.", nameof(pageNames));
        }

        var names = new List<string>(show.Slides.Count);
        foreach (Slide slide in show.Slides)
        {
            for (int i = 0; i < slides.Count; i++)
            {
                if (ReferenceEquals(slides[i], slide))
                {
                    names.Add(pageNames[i]);
                    break;
                }
            }
        }

        return new OdfCustomShow(show.Name, names);
    }
}

/// <summary>
/// Writes the settings of a presentation (spec 23 FR-ODP-389, the reverse of FR-ODP-326 to FR-ODP-328): <c>office:settings</c> of <c>settings.xml</c>
/// with the view, print and read-only settings, and <c>presentation:settings</c> of <c>content.xml</c> with the slide-show settings and the custom shows.
/// </summary>
/// <remarks>
/// <para>
/// <b>settings.xml.</b> <see cref="WriteSettings"/> writes two sets under their producer names: <c>ooo:view-settings</c> with the visible area and one
/// view (<c>view1</c>) in the <c>Views</c> map holding the grid and snap flags, the grid resolution, the zoom (<c>ZoomType</c> 0 for a percentage and
/// <c>ZoomFactor</c>), the selected page and the guides (<c>SnapLinesDrawing</c>, each guide as <c>V&lt;x&gt;</c> or <c>H&lt;y&gt;</c> in hundredths of a
/// millimeter, one after the other); and <c>ooo:configuration-settings</c> with <c>LoadReadonly</c> (read-only recommended) and the print settings
/// (<c>IsPrintDrawing</c>, <c>IsPrintNotes</c>, <c>IsPrintHandout</c> and <c>IsPrintOutline</c> from what is printed, <c>PrintQuality</c> 0, 1 or 2 for color, gray
/// and black and white, <c>IsPrintHiddenPages</c>, <c>IsPrintFitPage</c> and <c>SlidesPerHandout</c>). A value that is not declared is not written; lengths are whole hundredths of a
/// millimeter. The items that the model has no equivalent for (<see cref="OdfConfigNode"/>) are written back after the items above, a node whose name
/// the writer wrote itself yielding to it; sets of other names follow. The part declares <c>ooo:</c> although it uses it only in values:
/// <see cref="AlsoDeclare"/> goes to <see cref="OdfXmlPartWriter.Write"/>. The item names, the zoom type and the guide encoding are those that
/// LibreOffice writes and are not part of ODF (spec gap, see open question 19).
/// </para>
/// <para>
/// <b>presentation:settings.</b> <see cref="WritePresentationSettings"/> writes the element as the last child of <c>office:presentation</c>, after the
/// pages. From the slide-show settings: <c>presentation:full-screen</c> (false for a browsed show), <c>presentation:endless</c> (a loop, or a kiosk show),
/// <c>presentation:pause</c> (the restart interval of a kiosk show), <c>presentation:force-manual</c> (timings are not used), <c>presentation:animations</c>
/// (<c>enabled</c> or <c>disabled</c>), <c>presentation:start-page</c> (the page of the first slide of a range of slides) and <c>presentation:show</c>
/// (the name of the custom show that runs). The end of a range of slides has no ODF form and is recorded as an omission under <c>show.range.end</c>. The
/// other settings of ODF (mouse visibility and pen, stay on top, end-slide display) have no model equivalent; they are written back from the preserved
/// attributes. Each custom show is a <c>presentation:show</c> child with its name and the page names joined with <c>,</c>; a page name with a comma
/// cannot be told apart from two names and is reported as PS2306 (spec gap).
/// </para>
/// </remarks>
internal sealed class OdfSettingsWriter
{
    private const string ViewSettingsName = "ooo:view-settings";
    private const string ConfigurationSettingsName = "ooo:configuration-settings";
    private const string ViewId = "view1";
    /// <summary>How deep a settings tree can be nested.</summary>
    internal const int MaxConfigDepth = 16;


    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="profile">The target profile, which receives what is left out.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfSettingsWriter(OdfTargetProfile profile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _profile = profile;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Gets the namespaces that <c>settings.xml</c> uses only in attribute values: the <c>ooo:</c> of the set names.</summary>
    public static IReadOnlyCollection<OdfNamespace> AlsoDeclare { get; } = [OdfNamespace.Ooo];

    /// <summary>Writes <c>office:settings</c> as a child of the root element of <c>settings.xml</c>.</summary>
    /// <param name="xml">The writer of the part (the callback of <see cref="OdfXmlPartWriter.Write"/>).</param>
    /// <param name="view">The view settings, or <see langword="null"/> for none.</param>
    /// <param name="print">The print settings, or <see langword="null"/> for none.</param>
    /// <param name="readOnlyRecommended">Whether the presentation recommends being opened read-only (<c>LoadReadonly</c>), or <see langword="null"/> for no declaration.</param>
    /// <param name="preserved">The items that were read from <c>settings.xml</c> and have no equivalent in the model, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <c>office:settings</c> was written; <see langword="false"/> when there was nothing to write and the part has no children.</returns>
    /// <exception cref="ArgumentNullException">A node of <paramref name="preserved"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A preserved node has no name or type that its kind needs, or is nested deeper than 16 levels.</exception>
    public bool WriteSettings(XmlWriter xml, OdfViewSettings? view, PrintSettings? print, bool? readOnlyRecommended, IReadOnlyList<OdfConfigNode>? preserved = null)
    {
        ArgumentNullException.ThrowIfNull(xml);
        List<OdfConfigNode> viewItems = view is null ? [] : ViewItems(view);
        List<OdfConfigNode> configuration = ConfigurationItems(print, readOnlyRecommended);
        var sets = new List<OdfConfigNode>();
        MergeSet(sets, ViewSettingsName, viewItems, preserved);
        MergeSet(sets, ConfigurationSettingsName, configuration, preserved);
        if (preserved is not null)
        {
            foreach (OdfConfigNode node in preserved)
            {
                ArgumentNullException.ThrowIfNull(node, nameof(preserved));
                if (node.Kind == OdfConfigKind.Set && node.Name is not (ViewSettingsName or ConfigurationSettingsName))
                {
                    sets.Add(node);
                }
            }
        }

        if (sets.Count == 0)
        {
            return false;
        }

        MasterPageWriter.Start(xml, OdfNamespace.Office, "settings");
        foreach (OdfConfigNode set in sets)
        {
            WriteNode(xml, set, 0);
        }

        xml.WriteEndElement();
        return true;
    }

    /// <summary>
    /// Writes <c>presentation:settings</c> as the last child of <c>office:presentation</c> of <c>content.xml</c>, with one <c>presentation:show</c> per
    /// custom show; nothing is written when there are neither slide-show settings nor custom shows nor preserved attributes.
    /// </summary>
    /// <param name="xml">The writer of <c>content.xml</c>.</param>
    /// <param name="show">The slide-show settings, or <see langword="null"/> for none.</param>
    /// <param name="pageNames">The names of the pages of the deck in order, which the start page of a range of slides is looked up in.</param>
    /// <param name="customShows">The custom shows.</param>
    /// <param name="preservedAttributes">The attributes of <c>presentation:settings</c> (local names in the <c>presentation:</c> namespace) that the model has no equivalent for, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the element was written.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="show"/> and <paramref name="preservedAttributes"/> is <see langword="null"/>.</exception>
    public bool WritePresentationSettings(
        XmlWriter xml,
        SlideShowSettings? show,
        IReadOnlyList<string> pageNames,
        IReadOnlyList<OdfCustomShow> customShows,
        IReadOnlyList<KeyValuePair<string, string>>? preservedAttributes = null)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(pageNames);
        ArgumentNullException.ThrowIfNull(customShows);
        if (show is null && customShows.Count == 0 && preservedAttributes is not { Count: > 0 })
        {
            return false;
        }

        MasterPageWriter.Start(xml, OdfNamespace.Presentation, "settings");
        var written = new HashSet<string>(StringComparer.Ordinal);
        if (show is not null)
        {
            WriteShowAttributes(xml, show, pageNames, written);
        }

        if (preservedAttributes is not null)
        {
            foreach (KeyValuePair<string, string> attribute in preservedAttributes)
            {
                if (written.Add(attribute.Key))
                {
                    MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, attribute.Key, OdfMetaWriter.XmlSafe(attribute.Value));
                }
            }
        }

        foreach (OdfCustomShow custom in customShows)
        {
            ArgumentNullException.ThrowIfNull(custom, nameof(customShows));
            WriteCustomShow(xml, custom);
        }

        xml.WriteEndElement();
        return true;
    }

    private void WriteShowAttributes(XmlWriter xml, SlideShowSettings show, IReadOnlyList<string> pageNames, HashSet<string> written)
    {
        SlideShowRange range = show.Range;
        if (range.Kind == SlideShowRangeKind.Slides)
        {
            if (range.Start - 1 < pageNames.Count)
            {
                Attribute(xml, written, "start-page", OdfMetaWriter.XmlSafe(pageNames[range.Start - 1]));
            }

            if (range.End < pageNames.Count)
            {
                _profile.Omit(OdfTargetProfile.OmissionCode, "show.range.end");
            }
        }
        else if (range.Kind == SlideShowRangeKind.CustomShow && range.Show is { } custom)
        {
            Attribute(xml, written, "show", OdfMetaWriter.XmlSafe(custom.Name));
        }

        bool kiosk = show.Mode == SlideShowMode.Kiosk;
        Attribute(xml, written, "full-screen", OdfBoolean.Format(show.Mode != SlideShowMode.Browsed));
        Attribute(xml, written, "endless", OdfBoolean.Format(kiosk || show.EffectiveLoop));
        if (kiosk)
        {
            Attribute(xml, written, "pause", OdfDuration.Format(show.EffectiveKioskRestart));
        }

        Attribute(xml, written, "force-manual", OdfBoolean.Format(!show.EffectiveUseTimings));
        Attribute(xml, written, "animations", show.EffectiveShowAnimation ? "enabled" : "disabled");
    }

    private static void Attribute(XmlWriter xml, HashSet<string> written, string localName, string value)
    {
        if (written.Add(localName))
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, localName, value);
        }
    }

    private void WriteCustomShow(XmlWriter xml, OdfCustomShow custom)
    {
        var pages = new StringBuilder();
        foreach (string page in custom.PageNames)
        {
            ArgumentNullException.ThrowIfNull(page, nameof(custom));
            if (page.Contains(',', StringComparison.Ordinal))
            {
                Losses.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, "odf.show.pageNameComma");
            }

            if (pages.Length > 0)
            {
                _ = pages.Append(',');
            }

            _ = pages.Append(OdfMetaWriter.XmlSafe(page));
        }

        MasterPageWriter.Start(xml, OdfNamespace.Presentation, "show");
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "name", OdfMetaWriter.XmlSafe(custom.Name));
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "pages", pages.ToString());
        xml.WriteEndElement();
    }

    private static List<OdfConfigNode> ViewItems(OdfViewSettings view)
    {
        var items = new List<OdfConfigNode>();
        if (view.VisibleArea is { } area)
        {
            AddVisibleArea(items, area);
        }

        var entry = new List<OdfConfigNode> { OdfConfigNode.Item("ViewId", "string", ViewId) };
        Flag(entry, "GridIsVisible", view.GridVisible);
        Flag(entry, "IsSnapToGrid", view.SnapToGrid);
        Flag(entry, "IsSnapToPageMargins", view.SnapToPageMargins);
        Flag(entry, "IsSnapToSnapLines", view.SnapToGuides);
        Flag(entry, "IsSnapToObjectFrame", view.SnapToObjectFrame);
        Flag(entry, "IsSnapToObjectPoints", view.SnapToObjectPoints);
        if (view.VisibleArea is { } viewArea)
        {
            AddVisibleArea(entry, viewArea);
        }

        if (view.GridSpacing is { } spacing)
        {
            entry.Add(OdfConfigNode.Item("GridCoarseWidth", "int", Hundredths(spacing.Width)));
            entry.Add(OdfConfigNode.Item("GridCoarseHeight", "int", Hundredths(spacing.Height)));
        }

        if (view.ZoomPercent is { } zoom)
        {
            entry.Add(OdfConfigNode.Item("ZoomType", "short", "0"));
            entry.Add(OdfConfigNode.Item("ZoomFactor", "short", zoom.ToString(CultureInfo.InvariantCulture)));
        }

        if (view.SelectedPageIndex is { } selected)
        {
            entry.Add(OdfConfigNode.Item("SelectedPage", "short", selected.ToString(CultureInfo.InvariantCulture)));
        }

        if (view.Guides is { } guides)
        {
            var lines = new StringBuilder();
            foreach (OdfGuide guide in guides)
            {
                ArgumentNullException.ThrowIfNull(guide, nameof(view));
                _ = lines.Append(guide.IsVertical ? 'V' : 'H').Append(Hundredths(guide.Position));
            }

            if (lines.Length > 0)
            {
                entry.Add(OdfConfigNode.Item("SnapLinesDrawing", "string", lines.ToString()));
            }
        }

        if (entry.Count > 1)
        {
            items.Add(new OdfConfigNode(OdfConfigKind.MapIndexed, "Views", Children: [new OdfConfigNode(OdfConfigKind.MapEntry, null, Children: entry)]));
        }

        return items;
    }

    private static void AddVisibleArea(List<OdfConfigNode> items, Rect2D area)
    {
        items.Add(OdfConfigNode.Item("VisibleAreaTop", "int", Hundredths(area.Y)));
        items.Add(OdfConfigNode.Item("VisibleAreaLeft", "int", Hundredths(area.X)));
        items.Add(OdfConfigNode.Item("VisibleAreaWidth", "int", Hundredths(area.Width)));
        items.Add(OdfConfigNode.Item("VisibleAreaHeight", "int", Hundredths(area.Height)));
    }

    private List<OdfConfigNode> ConfigurationItems(PrintSettings? print, bool? readOnlyRecommended)
    {
        var items = new List<OdfConfigNode>();
        if (readOnlyRecommended is { } readOnly)
        {
            Flag(items, "LoadReadonly", readOnly);
        }

        if (print is null)
        {
            return items;
        }

        if (print.What is { } what)
        {
            Flag(items, "IsPrintDrawing", what == PrintWhat.Slides);
            Flag(items, "IsPrintNotes", what == PrintWhat.Notes);
            Flag(items, "IsPrintHandout", what is PrintWhat.Handouts1 or PrintWhat.Handouts2 or PrintWhat.Handouts3 or PrintWhat.Handouts4 or PrintWhat.Handouts6 or PrintWhat.Handouts9);
            Flag(items, "IsPrintOutline", what == PrintWhat.Outline);
            if (SlidesPerHandout(what) is { } slides)
            {
                items.Add(OdfConfigNode.Item("SlidesPerHandout", "short", slides));
            }
        }

        if (print.ColorMode is { } mode)
        {
            int quality = mode switch
            {
                PrintColorMode.Color => 0,
                PrintColorMode.Grayscale => 1,
                _ => 2,
            };
            items.Add(OdfConfigNode.Item("PrintQuality", "int", quality.ToString(CultureInfo.InvariantCulture)));
        }

        Flag(items, "IsPrintHiddenPages", print.PrintHiddenSlides);
        Flag(items, "IsPrintFitPage", print.ScaleToFitPaper);
        if (print.FrameSlides is not null)
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "print.frameSlides");
        }

        return items;
    }

    private static string? SlidesPerHandout(PrintWhat what)
    {
        return what switch
        {
            PrintWhat.Handouts1 => "1",
            PrintWhat.Handouts2 => "2",
            PrintWhat.Handouts3 => "3",
            PrintWhat.Handouts4 => "4",
            PrintWhat.Handouts6 => "6",
            PrintWhat.Handouts9 => "9",
            _ => null,
        };
    }

    private static void Flag(List<OdfConfigNode> items, string name, bool? value)
    {
        if (value is { } flag)
        {
            items.Add(OdfConfigNode.Item(name, "boolean", OdfBoolean.Format(flag)));
        }
    }

    private static string Hundredths(Length length)
    {
        return length.ToHundredthsOfMillimeter().ToString(CultureInfo.InvariantCulture);
    }

    // The Views map that the writer made with what is preserved of the map: the other items of the first view, and the other views.
    private static OdfConfigNode MergeViews(OdfConfigNode own, OdfConfigNode preserved)
    {
        if (own.Children is not { Count: > 0 } entries || preserved.Children is not { Count: > 0 } kept)
        {
            return own;
        }

        var items = new List<OdfConfigNode>(entries[0].Children ?? []);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (OdfConfigNode item in items)
        {
            _ = names.Add(item.Name ?? string.Empty);
        }

        foreach (OdfConfigNode item in kept[0].Children ?? [])
        {
            if (item.Name is { } name && names.Add(name))
            {
                items.Add(item);
            }
        }

        var merged = new List<OdfConfigNode> { entries[0] with { Children = items } };
        for (int i = 1; i < kept.Count; i++)
        {
            merged.Add(kept[i]);
        }

        return own with { Children = merged };
    }

    // Adds the set of a name: the items the writer made, then the preserved items of the set whose names it did not write.
    private static void MergeSet(List<OdfConfigNode> sets, string name, List<OdfConfigNode> own, IReadOnlyList<OdfConfigNode>? preserved)
    {
        var children = new List<OdfConfigNode>(own);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (OdfConfigNode item in own)
        {
            if (item.Name is not null)
            {
                _ = names.Add(item.Name);
            }
        }

        if (preserved is not null)
        {
            foreach (OdfConfigNode node in preserved)
            {
                ArgumentNullException.ThrowIfNull(node, nameof(preserved));
                if (node.Kind == OdfConfigKind.Set && string.Equals(node.Name, name, StringComparison.Ordinal) && node.Children is { } items)
                {
                    foreach (OdfConfigNode child in items)
                    {
                        ArgumentNullException.ThrowIfNull(child, nameof(preserved));
                        if (child.Name is null || names.Add(child.Name))
                        {
                            children.Add(child);
                        }
                        else if (child is { Kind: OdfConfigKind.MapIndexed, Name: "Views" }
                            && children.FindIndex(static node => node is { Kind: OdfConfigKind.MapIndexed, Name: "Views" }) is >= 0 and int views)
                        {
                            children[views] = MergeViews(children[views], child);
                        }
                    }
                }
            }
        }

        if (children.Count > 0)
        {
            sets.Add(new OdfConfigNode(OdfConfigKind.Set, name, Children: children));
        }
    }

    /// <summary>Writes a node of the settings tree with everything below it.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="node">The node.</param>
    /// <param name="depth">How many nodes are around it.</param>
    /// <exception cref="ArgumentException">The node has no name or type that its kind needs, or is nested too deep.</exception>
    internal static void WriteNode(XmlWriter xml, OdfConfigNode node, int depth)
    {
        if (depth > MaxConfigDepth)
        {
            throw new ArgumentException("A settings tree is at most " + MaxConfigDepth.ToString(CultureInfo.InvariantCulture) + " levels deep.", nameof(node));
        }

        string element = node.Kind switch
        {
            OdfConfigKind.Item => "config-item",
            OdfConfigKind.Set => "config-item-set",
            OdfConfigKind.MapIndexed => "config-item-map-indexed",
            OdfConfigKind.MapNamed => "config-item-map-named",
            OdfConfigKind.MapEntry => "config-item-map-entry",
            _ => throw new ArgumentException("The kind of a settings node is not defined.", nameof(node)),
        };
        if (node.Kind != OdfConfigKind.MapEntry && string.IsNullOrEmpty(node.Name))
        {
            throw new ArgumentException("A settings node other than an entry has a name.", nameof(node));
        }

        MasterPageWriter.Start(xml, OdfNamespace.Config, element);
        if (node.Name is { Length: > 0 } name)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Config, "name", OdfMetaWriter.XmlSafe(name));
        }

        if (node.Kind == OdfConfigKind.Item)
        {
            if (string.IsNullOrEmpty(node.Type))
            {
                throw new ArgumentException("A settings item has a type.", nameof(node));
            }

            MasterPageWriter.Attribute(xml, OdfNamespace.Config, "type", OdfMetaWriter.XmlSafe(node.Type));
            string text = OdfMetaWriter.XmlSafe(node.Value ?? string.Empty);
            if (text.Length > 0)
            {
                xml.WriteString(text);
            }
        }
        else if (node.Children is { } children)
        {
            foreach (OdfConfigNode child in children)
            {
                ArgumentNullException.ThrowIfNull(child, nameof(node));
                WriteNode(xml, child, depth + 1);
            }
        }

        xml.WriteEndElement();
    }
}
