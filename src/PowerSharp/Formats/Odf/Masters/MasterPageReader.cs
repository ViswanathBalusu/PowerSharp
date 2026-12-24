// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Masters;

/// <summary>A <c>style:master-page</c> as it was read, before it is known which master and layout it becomes (FR-ODP-085, FR-ODP-089).</summary>
internal sealed class OdfMasterPage
{
    /// <summary>Gets the <c>style:name</c>, which pages refer to and the outline styles start with.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the name to show: <c>style:display-name</c>, or the decoded <c>style:name</c>.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Gets the name of the page layout, or <see langword="null"/>.</summary>
    public string? PageLayoutName { get; init; }

    /// <summary>Gets the page size, or <see langword="null"/> when the page layout gives none.</summary>
    public Size2D? Size { get; init; }

    /// <summary>Gets or sets the background, or <see langword="null"/>.</summary>
    public Fill? Background { get; set; }

    /// <summary>Gets the ID of the master that PowerSharp wrote the page for, or <see langword="null"/>.</summary>
    public uint? MasterId { get; init; }

    /// <summary>Gets the ID of the layout that PowerSharp wrote the page for, or <see langword="null"/>.</summary>
    public uint? LayoutId { get; init; }

    /// <summary>Gets the name of that master, or <see langword="null"/>.</summary>
    public string? MasterMarkerName { get; init; }

    /// <summary>Gets the name of that layout, or <see langword="null"/>.</summary>
    public string? LayoutMarkerName { get; init; }

    /// <summary>Gets the type of that layout (<c>ps:layout-type</c>), or <see langword="null"/>.</summary>
    public string? LayoutTypeToken { get; init; }

    /// <summary>Gets or sets the placeholders of that master (<c>ps:master-shapes</c>), or <see langword="null"/> when the page does not have them.</summary>
    public List<OdfDrawingItem>? MasterItems { get; set; }

    /// <summary>Gets where the element is, or <see langword="null"/>.</summary>
    public DiagnosticLocation? Location { get; init; }

    /// <summary>Gets the shapes of the page, in paint order; they are detached until <see cref="MasterRegrouper"/> gives them a page.</summary>
    public List<OdfDrawingItem> Items { get; } = [];

    /// <summary>Gets the node that holds what the page has and nothing maps, until its master exists.</summary>
    public ModelNode Extras { get; } = new AutoShape();

    /// <summary>Gets the text styles of the page, which become those of its master.</summary>
    public MasterTextStyles? TextStyles { get; set; }

    /// <summary>Gets or sets the outline styles that belong to layouts and notes.</summary>
    public OdfOutlineStyles? OutlineStyles { get; set; }

    /// <summary>Gets or sets the master that the page became or joined.</summary>
    public SlideMaster? Master { get; set; }

    /// <summary>Gets or sets the layout that the page became, or <see langword="null"/> when its layouts come from the page layouts that slides use.</summary>
    public SlideLayout? Layout { get; set; }
}

/// <summary>
/// Reads <c>office:master-styles</c>: the layers and the master pages with their size, first slide number, background, outline styles, background objects
/// and placeholders (FR-ODP-085, FR-ODP-055).
/// </summary>
/// <remarks>The size of the first master page is the slide size of the presentation; another size is reported with PS2338 and its shapes keep their positions.</remarks>
internal sealed class MasterPageReader
{
    private const string DrawingPageFamily = "drawing-page";
    private const string PartName = "styles.xml";

    private readonly OdfReadContext _document;
    private readonly OdfPartContext _part;
    private readonly OdfDrawingReader _drawing;
    private readonly OutlineStyleMapper _outline;
    private readonly OdfFillMapper _fills;
    private readonly List<OdfMasterPage> _pages = [];
    private readonly Dictionary<string, OdfMasterPage> _byName = new(StringComparer.Ordinal);

    /// <summary>Initializes the reader.</summary>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <param name="layers">Receives the layers of the document.</param>
    /// <param name="part">The context of the part, or <see langword="null"/> to create one for <c>styles.xml</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="drawing"/> or <paramref name="layers"/> is <see langword="null"/>.</exception>
    public MasterPageReader(OdfDrawingReader drawing, LayerMapper layers, OdfPartContext? part = null)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(layers);
        _drawing = drawing;
        _document = drawing.Document;
        _part = part ?? new OdfPartContext(_document, OdfStyleSource.Styles, PartName);
        Layers = layers;
        _outline = new OutlineStyleMapper(_document);
        _fills = new OdfFillMapper(_document);
        Notes = new OdfNotesReader(drawing, layers);
        Handout = new OdfHandoutReader(drawing, layers);
    }

    /// <summary>Gets the layers of the document.</summary>
    public LayerMapper Layers { get; }

    /// <summary>Gets the reader of the notes of master pages and pages.</summary>
    public OdfNotesReader Notes { get; }

    /// <summary>Gets the reader of the handout master.</summary>
    public OdfHandoutReader Handout { get; }

    /// <summary>Gets the master pages, in document order.</summary>
    public IReadOnlyList<OdfMasterPage> Pages => _pages;

    /// <summary>
    /// Gets or sets what reads a child of a master page that is no shape and no notes: it returns <see langword="true"/> when it consumed the element. A child that nothing reads is preserved with the master.
    /// </summary>
    public Func<XmlReader, OdfMasterPage, bool>? ChildReader { get; set; }

    /// <summary>Reads <c>office:master-styles</c>.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public void ReadMasterStyles(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var loose = new AutoShape();
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.Draw, "layer-set"))
            {
                Layers.ReadLayerSet(child, _part);
            }
            else if (OdfNamespaces.IsElement(child, OdfNamespace.Style, "master-page"))
            {
                ReadMasterPage(child);
            }
            else if (_document.Presentation.HandoutMaster is null && OdfNamespaces.IsElement(child, OdfNamespace.Style, "handout-master"))
            {
                Handout.Read(child, _part);
            }
            else
            {
                // What is not mapped here is kept with the first master page.
                _part.Capture.CaptureElement(child, loose, PreservedAnchor.PartLevel);
            }
        });
        EnsureAny();
        foreach (PreservedPayload payload in loose.Preserved)
        {
            _pages[0].Extras.Preserved.Add(payload);
        }
    }

    /// <summary>Reads a <c>style:master-page</c>.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <returns>The page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public OdfMasterPage ReadMasterPage(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        OdpReader.CheckPage(_document.Scope);
        DiagnosticLocation? location = _part.Locate(reader);
        string name = OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "name") ?? string.Empty;
        string? layoutName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "page-layout-name");
        OdfStyleElement? layout = OdfPageLayouts.Find(_document, layoutName, location);
        Size2D? size = OdfPageLayouts.ReadSize(_document, layout, location, SlideSize.IsSlideExtent);
        bool first = _pages.Count == 0;
        if (first)
        {
            ApplyFirst(layout, size, location);
        }
        else if (size is { } other && _document.Presentation.SlideSize is var slide && (other.Width != slide.Width || other.Height != slide.Height))
        {
            _document.Losses.Report(DiagnosticDescriptors.MasterPagesWithDifferentSizes, location, deduplicationKey: "odf.masterpage.size");
        }

        bool markers = _document.Options.UseRoundTripMarkers;
        var page = new OdfMasterPage
        {
            Name = name,
            DisplayName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "display-name") is { Length: > 0 } shown ? shown : OdfName.Decode(name),
            PageLayoutName = layoutName,
            Size = size,
            MasterId = markers ? ReadId(reader, "master-id") : null,
            LayoutId = markers ? ReadId(reader, "layout-id") : null,
            MasterMarkerName = markers ? OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "master-name") : null,
            LayoutMarkerName = markers ? OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "layout-name") : null,
            LayoutTypeToken = markers ? OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "layout-type") : null,
            Location = location,
        };
        object frame = _document.Losses.Enter(page.Extras);
        page.Background = MapBackground(page, OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "style-name"), location);
        var styles = new MasterTextStyles();
        page.OutlineStyles = _outline.Map(name, styles);
        page.TextStyles = styles;
        if (name.Length == 0)
        {
            OdfValueSupport.ReportInvalid(_document.Scope, "style:name", location);
        }
        else if (!_byName.TryAdd(name, page))
        {
            _document.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.masterpage:" + name);
        }

        _pages.Add(page);
        _ = _part.Names.Record(page.Extras, OdfNamespace.Draw, "style-name", OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "style-name"));
        _ = _part.Capture.CaptureAttributes(reader, page.Extras, static r => IsMapped(r));

        var context = new OdfPageContext(_part, page, isMaster: true, Layers, page.Extras);
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (_drawing.TryRead(child, context, page.Items))
            {
                return;
            }

            if (markers && page.MasterItems is null && OdfNamespaces.IsElement(child, OdfNamespace.PowerSharp, "master-shapes"))
            {
                List<OdfDrawingItem> kept = page.MasterItems = [];
                OdfXmlWalk.ReadChildren(child, shape =>
                {
                    if (!_drawing.TryRead(shape, context, kept))
                    {
                        _part.Capture.CaptureElement(shape, page.Extras, PreservedAnchor.PartLevel);
                    }
                });
            }
            else if (OdfNamespaces.IsElement(child, OdfNamespace.Presentation, "notes"))
            {
                Notes.ReadMaster(child, page, _part);
            }
            else if (ChildReader?.Invoke(child, page) != true)
            {
                _part.Capture.CaptureElement(child, page.Extras, PreservedAnchor.PartLevel);
            }
        });
        OdfDrawingItem.SortByZIndex(page.Items);
        _document.Losses.Leave(frame);
        return page;
    }

    /// <summary>Finds the master page that a page names (FR-ODP-081); an unknown name gets the first one with PS2309.</summary>
    /// <param name="name">The value of <c>draw:master-page-name</c>, or <see langword="null"/>.</param>
    /// <param name="location">Where the page is, or <see langword="null"/>.</param>
    /// <returns>The master page. A document without any gets an empty one.</returns>
    public OdfMasterPage Find(string? name, DiagnosticLocation? location)
    {
        if (name is not null && _byName.TryGetValue(name, out OdfMasterPage? page))
        {
            return page;
        }

        _document.Scope.Diagnostics.Report(DiagnosticDescriptors.UnknownMasterPage, location, deduplicationKey: "odf.masterpage.unknown:" + name);
        return _pages[0];
    }

    /// <summary>Adds an empty master page when the document has none, so that every slide can have a master.</summary>
    public void EnsureAny()
    {
        if (_pages.Count == 0)
        {
            var styles = new MasterTextStyles();
            _pages.Add(new OdfMasterPage { Name = string.Empty, DisplayName = string.Empty, TextStyles = styles, OutlineStyles = _outline.Map(string.Empty, styles) });
        }
    }

    private static bool IsMapped(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) switch
        {
            OdfNamespace.Style => reader.LocalName is "name" or "display-name" or "page-layout-name",
            OdfNamespace.Draw => reader.LocalName == "style-name",
            OdfNamespace.PowerSharp => reader.LocalName is "master-id" or "layout-id" or "master-name" or "layout-name" or "layout-type",
            _ => false,
        };
    }

    private static uint? ReadId(XmlReader reader, string localName)
    {
        return OdfNumber.TryParseInt64(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, localName), out long id) && id is > 0 and <= uint.MaxValue ? (uint)id : null;
    }

    private void ApplyFirst(OdfStyleElement? layout, Size2D? size, DiagnosticLocation? location)
    {
        if (size is { } extent)
        {
            _document.Presentation.SlideSize = new SlideSize(extent.Width, extent.Height);
        }

        if (layout?.GetAttribute(OdfNamespace.Style, "first-page-number") is { } number && number.Trim() != "continue"
            && OdfNumber.TryReadInt32(number, _document.Scope, "style:first-page-number", location, out int value))
        {
            if (value is >= 0 and <= Presentation.MaxFirstSlideNumber)
            {
                _document.Presentation.LoadFirstSlideNumber(value);
            }
            else
            {
                OdfValueSupport.ReportInvalid(_document.Scope, "style:first-page-number", location);
            }
        }

        _outline.MapDefault(_document.Presentation.DefaultTextStyle);
    }

    // The drawing-page style of the master page, then its background style.
    private Fill? MapBackground(OdfMasterPage page, string? styleName, DiagnosticLocation? location)
    {
        var size = new Size2D(_document.Presentation.SlideSize.Width, _document.Presentation.SlideSize.Height);
        void Preserve(OdfStyleElement element)
        {
            OdfResourcePreservation.Preserve(_part, page.Extras, element);
        }

        var layers = OdfStyleLayers.Create(_document.Resolver, _document.Index);
        if (_document.Resolver.TryFindReferenced(DrawingPageFamily, styleName, OdfStyleSource.Styles, location, out OdfStyle style))
        {
            layers = layers.WithChain(style);
        }

        Fill? own = _fills.Map(layers.WithDefault(DrawingPageFamily), OdfPropertyGroup.DrawingPage, OdfStyleSource.Styles, location, size, Preserve);
        if (own is not null and not NoFill)
        {
            return own;
        }

        if (_document.Index.TryFindCommon(OdfStyleFamily.Presentation, page.Name + "-background", out OdfStyle background))
        {
            Fill? named = _fills.Map(OdfStyleLayers.Create(_document.Resolver, _document.Index).WithChain(background), OdfPropertyGroup.Graphic, OdfStyleSource.Styles, location, size, Preserve);
            return named is null or NoFill ? own ?? named : named;
        }

        return own;
    }
}
