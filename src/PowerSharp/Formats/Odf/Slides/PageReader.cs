// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Review;
using PowerSharp.Formats.Odf.Settings;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Slides;

/// <summary>
/// Reads the pages of <c>office:presentation</c> into slides (FR-ODP-080 to FR-ODP-084): name, master and layout, background, master shapes, hidden flag and
/// the header and footer items, with the shapes of the page.
/// </summary>
internal sealed class PageReader
{
    private const string PartName = "content.xml";
    /// <summary>The element with the date, the footer and the slide number of a slide as the shapes that they were (FR-ODP-089).</summary>
    internal const string SlideShapes = "slide-shapes";

    private const string DefaultName = "page";

    private readonly OdfReadContext _document;
    private readonly OdfDrawingReader _drawing;
    private readonly MasterPageReader _masters;
    private readonly OdfLayoutSynthesis _layouts;
    private readonly DrawingPageStyleReader _pageStyles;
    private readonly OdfCommentReader _comments;
    private readonly SmilTimingReader _timing;
    private readonly OdfTransitionReader _transitions;
    private readonly Dictionary<string, Slide> _byName = new(StringComparer.Ordinal);

    /// <summary>Initializes the reader. The masters exist already (<see cref="MasterRegrouper.Build"/>).</summary>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <param name="masters">The master pages.</param>
    /// <param name="layouts">Makes the layouts.</param>
    /// <param name="part">The context of the part, or <see langword="null"/> to create one for <c>content.xml</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="drawing"/>, <paramref name="masters"/> or <paramref name="layouts"/> is <see langword="null"/>.</exception>
    public PageReader(OdfDrawingReader drawing, MasterPageReader masters, OdfLayoutSynthesis layouts, OdfPartContext? part = null)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentNullException.ThrowIfNull(layouts);
        _drawing = drawing;
        _document = drawing.Document;
        _masters = masters;
        _layouts = layouts;
        Part = part ?? new OdfPartContext(_document, OdfStyleSource.Content, PartName);
        _pageStyles = new DrawingPageStyleReader(Part);
        _comments = new OdfCommentReader(Part);
        _timing = new SmilTimingReader(Part);
        _transitions = new OdfTransitionReader(Part);
        Settings = new PresentationSettingsReader(Part);
    }

    /// <summary>Gets the context of the part.</summary>
    public OdfPartContext Part { get; }

    /// <summary>
    /// Gets or sets what reads a child of a page that is no shape, no notes and no annotation: it returns <see langword="true"/> when it consumed the
    /// element. A child that nothing reads is preserved with the slide.
    /// </summary>
    public Func<XmlReader, Slide, bool>? ChildReader { get; set; }

    /// <summary>Gets the reader of the slide-show settings and of what belongs to the whole document.</summary>
    public PresentationSettingsReader Settings { get; }

    /// <summary>Finds a slide by the name of its page, the target of links.</summary>
    /// <param name="name">The <c>draw:name</c>.</param>
    /// <returns>The slide, or <see langword="null"/>.</returns>
    public Slide? FindSlide(string name)
    {
        return _byName.GetValueOrDefault(name);
    }

    /// <summary>Reads <c>office:presentation</c>: the declarations of headers, footers and dates, and the pages in document order.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public void ReadPresentation(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var loose = new AutoShape();
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (Part.Fields.TryReadDeclaration(child) || Settings.TryRead(child))
            {
                return;
            }

            if (OdfNamespaces.IsElement(child, OdfNamespace.Draw, "page"))
            {
                _ = ReadPage(child);
            }
            else
            {
                // What a producer adds: kept with the first slide.
                Part.Capture.CaptureElement(child, loose, PreservedAnchor.PartLevel);
            }
        });
        if (_document.Presentation.Slides.Count > 0)
        {
            foreach (PreservedPayload payload in loose.Preserved)
            {
                _document.Presentation.Slides[0].Preserved.Add(payload);
            }
        }

        Complete();
    }

    /// <summary>Resolves what needs every page: links to slides, and a layout for each master that no slide uses.</summary>
    public void Complete()
    {
        Part.Fields.ResolveSlideLinks(FindSlide);
        _drawing.Connectors.Resolve();
        _drawing.Actions.ResolveSlideLinks(FindSlide);
        _ = Part.ShapeIds.ReportUnresolved();
        _layouts.Complete(_masters.Pages);
        Settings.Complete(FindSlide);
        _document.TableTemplates.MapAll();
        _document.ApplyPlayback();
    }

    /// <summary>Reads a <c>draw:page</c> and appends its slide.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <returns>The slide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation has as many slides as it can, or the page exceeds a limit.</exception>
    public Slide ReadPage(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        OdpReader.CheckPage(Part.Scope);
        Presentation presentation = _document.Presentation;
        presentation.Slides.ThrowIfNoRoom(1);
        DiagnosticLocation? location = Part.Locate(reader);
        var slide = new Slide(presentation);
        _ = presentation.PageIds.AssignNewId(slide);
        object frame = _document.Losses.Enter(slide);
        ReadName(reader, slide, location);

        string? styleName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "style-name");
        string? layoutName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "presentation-page-layout-name");
        OdfMasterPage master = _masters.Find(OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "master-page-name"), location);
        _ = Part.Names.Record(slide, OdfNamespace.Draw, "style-name", styleName);
        _ = Part.Names.Record(slide, OdfNamespace.Presentation, "presentation-page-layout-name", layoutName);
        OdfStyleLayers layers = _pageStyles.Resolve(styleName, location);
        OdfPageHeaderFooter items = ReadProperties(reader, slide, layers, location);
        IReadOnlyCollection<string> pageIds = ReadIds(reader);
        _ = Part.Capture.CaptureAttributes(reader, slide, static r => IsMapped(r));

        var context = new OdfPageContext(Part, master, isMaster: false, _masters.Layers, slide);
        var shapes = new List<OdfDrawingItem>();
        var comments = new List<OdfAnnotation>();
        var animations = new List<OdfStyleElement>();
        List<OdfDrawingItem>? declared = null;
        OdfNotesPage? notes = null;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (_drawing.TryRead(child, context, shapes) || _comments.TryRead(child, comments))
            {
                return;
            }

            if (declared is null && master.Layout is not null && OdfNamespaces.IsElement(child, OdfNamespace.PowerSharp, SlideShapes))
            {
                List<OdfDrawingItem> kept = declared = [];
                OdfXmlWalk.ReadChildren(child, shape =>
                {
                    if (!_drawing.TryRead(shape, context, kept))
                    {
                        Part.Capture.CaptureElement(shape, slide, PreservedAnchor.PartLevel);
                    }
                });
            }
            else if (OdfNamespaces.Identify(child.NamespaceURI) == OdfNamespace.Anim)
            {
                // Read into the timing when the shapes that it refers to are on the slide.
                animations.Add(OdfStyleElement.Read(child, Part.Scope));
            }
            else if (notes is null && OdfNamespaces.IsElement(child, OdfNamespace.Presentation, "notes"))
            {
                notes = _masters.Notes.Read(child, master, Part);
            }
            else if (ChildReader?.Invoke(child, slide) != true)
            {
                Part.Capture.CaptureElement(child, slide, PreservedAnchor.PartLevel);
            }
        });
        OdfDrawingItem.SortByZIndex(shapes);
        foreach (OdfDrawingItem item in declared ?? [])
        {
            shapes.Insert(Math.Min(item.Order ?? int.MaxValue, shapes.Count), item);
        }

        slide.Layout = _layouts.Link(master, layoutName, shapes, location);
        presentation.Slides.AttachLast(slide);
        foreach (OdfDrawingItem item in shapes)
        {
            OdfLayoutSynthesis.Attach(slide, item.Shape);
        }

        if (declared is null)
        {
            ApplyHeaderFooter(slide, items);
        }

        if (notes is not null)
        {
            _masters.Notes.Attach(slide, notes, Part);
        }

        _comments.Attach(slide, comments);
        _transitions.Read(slide, layers, _timing.Read(slide, pageIds, animations, location), location);
        _document.Losses.Leave(frame);
        return slide;
    }

    private static HashSet<string> ReadIds(XmlReader reader)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? id in (ReadOnlySpan<string?>)[OdfNamespaces.GetAttribute(reader, OdfNamespace.Xml, "id"), OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "id")])
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                _ = ids.Add(id.Trim());
            }
        }

        return ids;
    }

    private static bool IsMapped(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) switch
        {
            OdfNamespace.Draw => reader.LocalName is "name" or "style-name" or "master-page-name" or "id",
            OdfNamespace.Xml => reader.LocalName == "id",
            OdfNamespace.Presentation => reader.LocalName is "presentation-page-layout-name" or "use-header-name" or "use-footer-name" or "use-date-time-name",
            _ => false,
        };
    }

    // page<n> is what producers call a page that the user did not name.
    private static bool IsDefaultName(string name)
    {
        return name.Length > DefaultName.Length
            && name.StartsWith(DefaultName, StringComparison.Ordinal)
            && !name.AsSpan(DefaultName.Length).ContainsAnyExceptInRange('0', '9');
    }

    private void ReadName(XmlReader reader, Slide slide, DiagnosticLocation? location)
    {
        if (OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "name") is not { Length: > 0 } name)
        {
            return;
        }

        if (IsDefaultName(name))
        {
            _ = Part.Names.Record(slide, OdfNamespace.Draw, "name", name);
        }
        else
        {
            slide.Name = name;
        }

        if (!_byName.TryAdd(name, slide))
        {
            Part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.page:" + name);
        }
    }

    private OdfPageHeaderFooter ReadProperties(XmlReader reader, Slide slide, OdfStyleLayers layers, DiagnosticLocation? location)
    {
        _pageStyles.ApplyBackground(slide, layers, new Size2D(_document.Presentation.SlideSize.Width, _document.Presentation.SlideSize.Height), location);
        if (!_pageStyles.ReadFlag(layers, "background-objects-visible", location))
        {
            slide.ShowMasterShapes = false;
        }

        if (layers.TryResolve(new OdfPropertySpec(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "visibility"), out OdfEmittedValue visibility))
        {
            switch (visibility.Value.Trim())
            {
                case "hidden":
                    slide.Hidden = true;
                    break;
                case "visible":
                    break;
                default:
                    OdfValueSupport.ReportInvalid(Part.Scope, "presentation:visibility", location);
                    break;
            }
        }

        return Part.Fields.ResolveHeaderFooter(
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "use-header-name"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "use-footer-name"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "use-date-time-name"),
            layers,
            location);
    }


    // An item that is displayed is a placeholder of the slide, with the text of the declaration it uses. A master without the item has nothing to display.
    private static void ApplyHeaderFooter(Slide slide, OdfPageHeaderFooter items)
    {
        SlideHeaderFooter target = slide.HeaderFooter;
        if (items.SlideNumberVisible && HasSource(slide, PlaceholderType.SlideNumber))
        {
            target.SetSlideNumberVisible(true);
        }

        if (items.FooterVisible && HasSource(slide, PlaceholderType.Footer))
        {
            target.FooterText = items.FooterText is { } text ? OdfPageText.Clean(text) : string.Empty;
        }

        if (items.DateTimeVisible && HasSource(slide, PlaceholderType.DateTime))
        {
            ShowDateTime(slide, target, items.DateTime);
        }
    }

    /// <summary>Shows the date of a page: a field, or the text of a fixed date.</summary>
    /// <param name="page">The page, whose master has a date placeholder.</param>
    /// <param name="target">The header and footer items of the page.</param>
    /// <param name="date">The date, or <see langword="null"/> for an empty one.</param>
    internal static void ShowDateTime(SlideBase page, SlideHeaderFooter target, OdfPageDateTime? date)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (date is { IsFixed: false } automatic)
        {
            target.SetDateTimeVisible(true);
            ShowField(page, automatic.Format);
        }
        else
        {
            target.DateTime = DateTimeItem.Fixed(OdfPageText.Clean(date?.Text ?? string.Empty));
        }
    }

    private static bool HasSource(Slide slide, PlaceholderType type)
    {
        return HeaderFooterItems.FindSource(slide, type, HeaderFooterSeams.Default) is AutoShape;
    }

    // The field without the text it would show now: a document that is read does not depend on the clock.
    private static void ShowField(SlideBase page, FieldType format)
    {
        foreach (Shape shape in HeaderFooterItems.Find(page, PlaceholderType.DateTime))
        {
            if (shape is not ITextBodyOwner owner)
            {
                continue;
            }

            var body = new TextBody();
            _ = body.Paragraphs[0].AppendField(format);
            owner.SetTextBody(body);
        }
    }
}

/// <summary>Text of a declaration as text of a slide.</summary>
internal static class OdfPageText
{
    /// <summary>Replaces the control characters that the text of a paragraph cannot hold with spaces; line ends stay.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text to show.</returns>
    public static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char c = source[i];
                span[i] = char.IsControl(c) && c is not ('\n' or '\r' or '\t') ? ' ' : c;
            }
        });
    }
}
