// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Slides;

/// <summary>A <c>presentation:notes</c> of a page as it was read, before its slide is in the presentation.</summary>
/// <param name="Slide">The detached notes slide.</param>
/// <param name="Items">Its shapes, in paint order.</param>
/// <param name="HeaderFooter">The header and footer items it shows.</param>
internal sealed record OdfNotesPage(NotesSlide Slide, List<OdfDrawingItem> Items, OdfPageHeaderFooter HeaderFooter);

/// <summary>
/// Reads <c>presentation:notes</c>: of a page into the notes slide (FR-ODP-320), and of the first master page that has one into the notes master
/// (FR-ODP-321).
/// </summary>
/// <remarks>
/// ODF has one notes layout for each master page and the model one notes master. LibreOffice and PowerSharp repeat the same layout on every master page, so
/// the notes of the other master pages are preserved with them, and PS2324 is reported only for a layout that differs from the first one in the size of the
/// page or in its frames. A notes page keeps the box of each frame that is not where the notes master has it, so no notes page moves.
/// </remarks>
internal sealed class OdfNotesReader
{
    private const uint BodyIndex = 1;

    // The unit of the lengths that producers round to: 0.01 mm.
    private const long BoxTolerance = 360;

    private readonly OdfDrawingReader _drawing;
    private readonly OdfReadContext _document;
    private readonly LayerMapper _layers;
    private OdfMasterPage? _owner;
    private string? _layout;

    /// <summary>Initializes the reader.</summary>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <param name="layers">The layers of the document.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfNotesReader(OdfDrawingReader drawing, LayerMapper layers)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(layers);
        _drawing = drawing;
        _document = drawing.Document;
        _layers = layers;
    }

    /// <summary>Reads the <c>presentation:notes</c> of a master page: the first one becomes the notes master, every other one is preserved with its page.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The master page.</param>
    /// <param name="part">The part that holds it.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void ReadMaster(XmlReader reader, OdfMasterPage page, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(part);
        DiagnosticLocation? location = part.Locate(reader);
        string? layoutName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "page-layout-name");
        Size2D? size = OdfPageLayouts.ReadSize(_document, OdfPageLayouts.Find(_document, layoutName, location), location, OdfPageLayouts.IsNotesExtent);
        if (_owner is not null)
        {
            part.Capture.CaptureElement(reader, page.Extras, PreservedAnchor.PartLevel);
            if (DescribeLayout(size, page.Extras.Preserved[^1]) != _layout)
            {
                part.Scope.Diagnostics.Report(DiagnosticDescriptors.SeveralNotesLayoutsMergedIntoOne, location, deduplicationKey: "odf.notes.layout:" + page.Name);
            }

            return;
        }

        _owner = page;
        var master = new NotesMaster(_document.Presentation);
        if (size is { } extent)
        {
            _document.Presentation.LoadNotesSize(extent);
        }

        if (page.OutlineStyles is { Notes.IsEmpty: false } styles)
        {
            master.NotesStyle.CopyFrom(styles.Notes, null);
        }

        string? styleName = RecordNames(reader, master, part);
        var pageStyle = new DrawingPageStyleReader(part);
        pageStyle.ApplyBackground(master, pageStyle.Resolve(styleName, location), _document.Presentation.NotesSize, location);
        List<OdfDrawingItem> items = ReadItems(reader, master, page, part, isMaster: true);
        var frames = new List<string>(items.Count);
        foreach (OdfDrawingItem item in items)
        {
            if (item.Placeholder is { } frame)
            {
                frames.Add(DescribeFrame(frame.Class, frame.Bounds));
            }
        }

        _layout = DescribeLayout(size, frames);
        _ = _document.Presentation.SetNotesMaster(master);
        AttachMasterItems(master, items, part);
    }

    /// <summary>Reads the <c>presentation:notes</c> of a page. The notes slide is complete after <see cref="Attach"/>.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The master page of the slide.</param>
    /// <param name="part">The part that holds it.</param>
    /// <returns>The notes page.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfNotesPage Read(XmlReader reader, OdfMasterPage page, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(part);
        DiagnosticLocation? location = part.Locate(reader);
        OdfMasterPage owner = EnsureMaster(page);
        var notes = new NotesSlide(_document.Presentation);
        string? styleName = RecordNames(reader, notes, part);
        var pageStyle = new DrawingPageStyleReader(part);
        OdfStyleLayers layers = pageStyle.Resolve(styleName, location);
        pageStyle.ApplyBackground(notes, layers, _document.Presentation.NotesSize, location);
        notes.ShowMasterShapes = pageStyle.ReadFlag(layers, "background-objects-visible", location);
        OdfPageHeaderFooter items = part.Fields.ResolveHeaderFooter(
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "use-header-name"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "use-footer-name"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "use-date-time-name"),
            layers,
            location);
        return new OdfNotesPage(notes, ReadItems(reader, notes, owner, part, isMaster: false), items);
    }

    /// <summary>Gives a slide of the presentation its notes.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="page">The notes page.</param>
    /// <param name="part">The part that holds it.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Attach(Slide slide, OdfNotesPage page, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(part);
        NotesMaster master = _document.Presentation.NotesMaster!;
        slide.Notes = page.Slide;
        var seen = new HashSet<PlaceholderType>();
        foreach (OdfDrawingItem item in page.Items)
        {
            if (item.Placeholder is { } frame)
            {
                if (!OdfNotesPlaceholders.TryGetMasterIndex(frame.Type, out _) || !seen.Add(frame.Type))
                {
                    PlaceholderReader.ReportUnmatched(part.Scope, frame.Class, frame.Location);
                    item.Shape.Placeholder = null;
                }
                else
                {
                    Shape? parent = FindOnMaster(master, frame.Type);
                    item.Shape.Placeholder = parent?.Placeholder is { } source && frame.Type != PlaceholderType.Body
                        ? source
                        : new Placeholder(frame.Type, frame.Type == PlaceholderType.Body ? BodyIndex : null);
                    if (!frame.UserTransformed && parent is not null && IsSamePlace(item.Shape.DeclaredTransform, parent.DeclaredTransform))
                    {
                        item.Shape.DeclaredTransform = null;
                    }
                }
            }

            OdfLayoutSynthesis.Attach(page.Slide, item.Shape);
        }

        ApplyItems(page.Slide, master, page.HeaderFooter);
    }

    // LibreOffice shows a number, and a header, footer or date only when the page uses a declaration; its own empty items show nothing.
    private static void ApplyItems(NotesSlide notes, NotesMaster master, OdfPageHeaderFooter items)
    {
        SlideHeaderFooter target = notes.HeaderFooter;
        if (items.HeaderVisible && !string.IsNullOrEmpty(items.HeaderText) && Lacks(notes, master, PlaceholderType.Header))
        {
            target.HeaderText = OdfPageText.Clean(items.HeaderText);
        }

        if (items.DateTimeVisible && items.DateTime is { } date && Lacks(notes, master, PlaceholderType.DateTime))
        {
            PageReader.ShowDateTime(notes, target, date);
        }

        if (items.FooterVisible && !string.IsNullOrEmpty(items.FooterText) && Lacks(notes, master, PlaceholderType.Footer))
        {
            target.FooterText = OdfPageText.Clean(items.FooterText);
        }

        if (items.SlideNumberVisible && Lacks(notes, master, PlaceholderType.SlideNumber))
        {
            target.SetSlideNumberVisible(true);
        }
    }

    private static bool Lacks(NotesSlide notes, NotesMaster master, PlaceholderType type)
    {
        return HeaderFooterItems.Find(notes, type).Count == 0 && FindOnMaster(master, type) is AutoShape;
    }

    private static Shape? FindOnMaster(NotesMaster master, PlaceholderType type)
    {
        foreach (Shape shape in master.Shapes.Shapes)
        {
            if (shape.Placeholder?.Type == type)
            {
                return shape;
            }
        }

        return null;
    }

    private static bool IsSamePlace(DeclaredTransform? own, DeclaredTransform? master)
    {
        return own is { Offset: { } offset, Extent: { } extent } && own.Rotation is null
            && master is { Offset: { } masterOffset, Extent: { } masterExtent }
            && IsNear(offset.X, masterOffset.X) && IsNear(offset.Y, masterOffset.Y) && IsNear(extent.Width, masterExtent.Width) && IsNear(extent.Height, masterExtent.Height);
    }

    private static bool IsNear(Length left, Length right)
    {
        return Math.Abs(left.Emu - right.Emu) <= BoxTolerance;
    }

    private static void AttachMasterItems(NotesMaster master, List<OdfDrawingItem> items, OdfPartContext part)
    {
        var seen = new HashSet<PlaceholderType>();
        foreach (OdfDrawingItem item in items)
        {
            if (item.Placeholder is { } frame)
            {
                if (OdfNotesPlaceholders.TryGetMasterIndex(frame.Type, out uint? index) && seen.Add(frame.Type))
                {
                    item.Shape.Placeholder = new Placeholder(frame.Type, index);
                }
                else
                {
                    PlaceholderReader.ReportUnmatched(part.Scope, frame.Class, frame.Location);
                    item.Shape.Placeholder = null;
                }
            }

            OdfLayoutSynthesis.Attach(master, item.Shape);
        }
    }

    private static string? RecordNames(XmlReader reader, SlideBase page, OdfPartContext part)
    {
        string? styleName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "style-name");
        _ = part.Names.Record(page, OdfNamespace.Draw, "style-name", styleName);
        _ = part.Names.Record(page, OdfNamespace.Style, "page-layout-name", OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "page-layout-name"));
        _ = part.Capture.CaptureAttributes(reader, page, static r => OdfNamespaces.Identify(r.NamespaceURI) switch
        {
            OdfNamespace.Draw => r.LocalName == "style-name",
            OdfNamespace.Style => r.LocalName == "page-layout-name",
            OdfNamespace.Presentation => r.LocalName is "use-header-name" or "use-footer-name" or "use-date-time-name",
            _ => false,
        });
        return styleName;
    }

    private static string DescribeFrame(string presentationClass, Rect2D? bounds)
    {
        return bounds is { } box
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{presentationClass} {Round(box.Location.X)} {Round(box.Location.Y)} {Round(box.Size.Width)} {Round(box.Size.Height)}")
            : presentationClass;
    }

    // Tenths of a millimeter: the same layout written twice can differ in the last digit.
    private static long Round(Length value)
    {
        return (value.Emu + 1_800) / 3_600;
    }

    private static string DescribeLayout(Size2D? size, List<string> frames)
    {
        frames.Sort(StringComparer.Ordinal);
        return DescribeFrame("size", size is { } extent ? new Rect2D(default, extent) : null) + "|" + string.Join('|', frames);
    }

    // The same description from the element as it was preserved.
    private string DescribeLayout(Size2D? size, PreservedPayload payload)
    {
        var frames = new List<string>();
        using XmlReader reader = OdfPayloadXml.Open(payload, _document.Scope);
        if (reader.NodeType == XmlNodeType.Element)
        {
            OdfXmlWalk.ReadChildren(reader, child =>
            {
                if (OdfNamespaces.GetAttribute(child, OdfNamespace.Presentation, "class") is { } presentationClass)
                {
                    frames.Add(DescribeFrame(presentationClass.Trim(), ReadBox(child)));
                }

                child.Skip();
            });
        }

        return DescribeLayout(size, frames);
    }

    private static Rect2D? ReadBox(XmlReader reader)
    {
        return Read("x", out Length x) & Read("y", out Length y) & Read("width", out Length width) & Read("height", out Length height)
            ? new Rect2D(x, y, width, height)
            : null;

        bool Read(string localName, out Length value)
        {
            return OdfLength.TryParse(OdfNamespaces.GetAttribute(reader, OdfNamespace.Svg, localName), out value);
        }
    }

    // A document whose masters have no notes, but its slides do, gets the notes master of a new presentation with the notes style of the first such slide.
    private OdfMasterPage EnsureMaster(OdfMasterPage page)
    {
        if (_owner is null)
        {
            _owner = page;
            NotesMaster master = _document.Presentation.EnsureNotesMaster();
            if (page.OutlineStyles is { Notes.IsEmpty: false } styles)
            {
                master.NotesStyle.CopyFrom(styles.Notes, null);
            }
        }

        return _owner;
    }

    private List<OdfDrawingItem> ReadItems(XmlReader reader, SlideBase target, OdfMasterPage page, OdfPartContext part, bool isMaster)
    {
        var context = new OdfPageContext(part, page, isMaster, _layers, target) { IsNotes = true };
        var items = new List<OdfDrawingItem>();
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (!_drawing.TryRead(child, context, items))
            {
                part.Capture.CaptureElement(child, target, PreservedAnchor.PartLevel);
            }
        });
        OdfDrawingItem.SortByZIndex(items);
        return items;
    }
}

/// <summary>The placeholders that a notes master or a handout master can have, with the indexes that PowerPoint gives them.</summary>
internal static class OdfNotesPlaceholders
{
    /// <summary>Gets the index of a placeholder on the master.</summary>
    /// <param name="type">The placeholder type.</param>
    /// <param name="index">The index, <see langword="null"/> for the header.</param>
    /// <returns><see langword="false"/> for a type that notes do not have.</returns>
    public static bool TryGetMasterIndex(PlaceholderType type, out uint? index)
    {
        index = type switch
        {
            PlaceholderType.DateTime => 1,
            PlaceholderType.SlideImage => 2,
            PlaceholderType.Body => 3,
            PlaceholderType.Footer => 4,
            PlaceholderType.SlideNumber => 5,
            _ => null,
        };
        return index is not null || type == PlaceholderType.Header;
    }
}
