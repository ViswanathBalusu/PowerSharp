// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Masters;

/// <summary>
/// Makes the layouts of the masters: one for each pair of a master page and a presentation page layout that a slide uses (FR-ODP-086, FR-ODP-090), with the
/// placeholders that slides need and the page layout lacks (FR-ODP-091), and links the placeholders of the slides to them (FR-ODP-087).
/// </summary>
/// <remarks>
/// <para>
/// The type of a layout comes from the kinds of its boxes through the AutoLayout table of the writer (<see cref="OdfAutoLayoutTable"/>, spec 23 table 5.2).
/// The box of a placeholder is, in this order: the box that the slide which first uses the layout gives the placeholder, when that slide did not move it
/// (<c>presentation:user-transformed</c> absent); the box of the page layout, a length or a percentage of the page; the place the AutoLayout row gives it
/// between the title and the outline of the master. The slide comes first because LibreOffice 26.8 writes boxes into its page layouts that are not where it
/// shows the placeholders (in a document it made, the title box is at 2.058 cm, 1.743 cm and every title frame at 1.4 cm, 0.628 cm, and some boxes have a
/// negative width), while an unmoved frame always carries the position that is shown; the slides still inherit their bounds.
/// </para>
/// <para>A slide without a page layout gets a layout made from its own placeholders; slides with the same kinds share it.</para>
/// </remarks>
internal sealed class OdfLayoutSynthesis
{
    private const uint FirstContentIndex = 1;
    private const uint DateTimeIndex = 10;
    private const uint FooterIndex = 11;
    private const uint SlideNumberIndex = 12;
    private const uint FirstAddedIndex = 13;

    // Where the title and the outline of a master without them are: the default master of a LibreOffice document of 28 cm by 15.75 cm, in 1/100,000 of the page.
    private static readonly (int X, int Y, int Width, int Height) s_defaultTitle = (5_000, 3_987, 90_000, 16_692);
    private static readonly (int X, int Y, int Width, int Height) s_defaultArea = (5_000, 23_397, 90_000, 57_994);

    private static readonly Dictionary<string, string> s_names = new(StringComparer.Ordinal)
    {
        ["title"] = "Title Slide",
        ["obj"] = "Title and Content",
        ["twoObj"] = "Two Content",
        ["txAndObj"] = "Text and Content",
        ["objAndTx"] = "Content and Text",
        ["objOverTx"] = "Content over Text",
        ["txOverObj"] = "Text over Content",
        ["fourObj"] = "Four Content",
        ["titleOnly"] = "Title Only",
        ["blank"] = "Blank",
        ["vertTitleAndTx"] = "Vertical Title and Text",
        ["vertTx"] = "Title and Vertical Text",
        ["cust"] = "Custom",
    };

    private readonly OdfReadContext _document;
    private readonly Dictionary<(OdfMasterPage Page, string Key), SlideLayout> _layouts = [];

    /// <summary>Initializes the synthesis.</summary>
    /// <param name="document">The context of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OdfLayoutSynthesis(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
    }

    /// <summary>
    /// Gets the layout of a slide, making it when this is the first slide that uses it, and links the placeholders among the shapes of the slide to it. A
    /// placeholder of a kind that no slide layout has becomes an ordinary shape (PS2311).
    /// </summary>
    /// <param name="page">The master page of the slide, whose master exists (<see cref="MasterRegrouper"/>).</param>
    /// <param name="pageLayoutName">The name of the presentation page layout, or <see langword="null"/>.</param>
    /// <param name="items">The shapes of the slide, detached.</param>
    /// <param name="location">Where the slide is, or <see langword="null"/>.</param>
    /// <returns>The layout, attached to its master.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="items"/> is <see langword="null"/>.</exception>
    public SlideLayout Link(OdfMasterPage page, string? pageLayoutName, IReadOnlyList<OdfDrawingItem> items, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(items);
        var frames = new List<OdfDrawingItem>();
        foreach (OdfDrawingItem item in items)
        {
            // The layout is the one that PowerSharp wrote, so the placeholder is the one that the slide had.
            if (page.Layout is not null && item.Marker is { } marker)
            {
                item.Shape.Placeholder = marker;
                if (item.Placeholder is { UserTransformed: false })
                {
                    item.Shape.DeclaredTransform = null;
                }

                continue;
            }

            if (item.Placeholder is not { } placeholder)
            {
                continue;
            }

            if (PlaceholderReader.IsSlideType(placeholder.Type))
            {
                frames.Add(item);
            }
            else
            {
                PlaceholderReader.ReportUnmatched(_document.Scope, placeholder.Class, placeholder.Location);
                item.Placeholder = null;
                item.Shape.Placeholder = null;
            }
        }

        SlideLayout layout = page.Layout ?? FindOrCreate(page, pageLayoutName, frames, location);
        LinkFrames(layout, page, frames);
        return layout;
    }

    /// <summary>Gives every master without a layout one that has the placeholders of the master, so that slides can be added to it.</summary>
    /// <param name="pages">The master pages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is <see langword="null"/>.</exception>
    public void Complete(IReadOnlyList<OdfMasterPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        foreach (OdfMasterPage page in pages)
        {
            if (page.Master is { Layouts.Count: 0 })
            {
                var boxes = new List<Box>();
                foreach (PlaceholderType type in (ReadOnlySpan<PlaceholderType>)[PlaceholderType.Title, PlaceholderType.Body])
                {
                    if (FindOnMaster(page.Master, type) is not null)
                    {
                        boxes.Add(new Box(OdfPlaceholderMap.GetClass(type), false, null));
                    }
                }

                _ = Create(page, boxes);
            }
        }
    }

    /// <summary>Sets the type of a layout from the kinds of its placeholders (spec 23 table 5.2).</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="placeholders">The class, box and direction of its placeholders, in order.</param>
    /// <returns>The row of the AutoLayout table.</returns>
    internal static AutoLayoutEntry SetType(SlideLayout layout, IReadOnlyList<AutoLayoutPlaceholder> placeholders)
    {
        AutoLayoutEntry row = OdfAutoLayoutTable.Select(placeholders);
        layout.SetLayoutTypeFromToken(row.Token);
        return row;
    }

    /// <summary>Makes a placeholder shape for a master or a layout.</summary>
    /// <param name="placeholder">The marker.</param>
    /// <param name="bounds">The box, or <see langword="null"/> to inherit it.</param>
    /// <returns>The detached shape.</returns>
    internal static AutoShape CreatePlaceholder(Placeholder placeholder, Rect2D? bounds)
    {
        return new AutoShape
        {
            Placeholder = placeholder,
            DeclaredTransform = bounds is { } box ? new DeclaredTransform(box.Location, box.Size, null, null, null) : null,
        };
    }

    /// <summary>Attaches a shape to a page and names it after its placeholder when it has no name.</summary>
    /// <param name="page">The page.</param>
    /// <param name="shape">The detached shape.</param>
    internal static void Attach(SlideBase page, Shape shape)
    {
        page.Shapes.Shapes.AttachLast(shape);
        if (shape.Name.Length == 0 && shape.Placeholder is { } placeholder)
        {
            shape.Name = NameOf(placeholder.Type) + " " + shape.Id.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Finds the first placeholder of a type on a master.</summary>
    /// <param name="master">The master.</param>
    /// <param name="type">The type.</param>
    /// <returns>The shape, or <see langword="null"/>.</returns>
    internal static Shape? FindOnMaster(SlideMaster master, PlaceholderType type)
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

    private static string NameOf(PlaceholderType type)
    {
        return type switch
        {
            PlaceholderType.Title or PlaceholderType.CenteredTitle => "Title",
            PlaceholderType.Subtitle => "Subtitle",
            PlaceholderType.Body => "Text Placeholder",
            PlaceholderType.Picture => "Picture Placeholder",
            PlaceholderType.Chart => "Chart Placeholder",
            PlaceholderType.Table => "Table Placeholder",
            PlaceholderType.Diagram => "Diagram Placeholder",
            PlaceholderType.DateTime => "Date Placeholder",
            PlaceholderType.Footer => "Footer Placeholder",
            PlaceholderType.SlideNumber => "Slide Number Placeholder",
            PlaceholderType.Header => "Header Placeholder",
            PlaceholderType.SlideImage => "Slide Image Placeholder",
            _ => "Content Placeholder",
        };
    }

    private static Rect2D PartOfPage(SlideSize page, (int X, int Y, int Width, int Height) parts)
    {
        return new Rect2D(new Ratio(parts.X).Of(page.Width), new Ratio(parts.Y).Of(page.Height), new Ratio(parts.Width).Of(page.Width), new Ratio(parts.Height).Of(page.Height));
    }

    private static Rect2D? BoundsOf(Shape? shape)
    {
        return shape?.DeclaredTransform is { Offset: { } offset, Extent: { } extent } ? new Rect2D(offset, extent) : null;
    }

    private SlideLayout FindOrCreate(OdfMasterPage page, string? pageLayoutName, List<OdfDrawingItem> frames, DiagnosticLocation? location)
    {
        List<Box>? boxes = string.IsNullOrEmpty(pageLayoutName) ? null : ReadBoxes(pageLayoutName, location);
        string key;
        if (boxes is null)
        {
            // No page layout: the kinds of the slide's own placeholders name the layout, and an empty page layout name is never a style name.
            boxes = [];
            key = "\n";
            foreach (OdfDrawingItem frame in frames)
            {
                string presentationClass = OdfPlaceholderMap.NormalizeObject(frame.Placeholder!.Class, out _);
                if (OdfAutoLayoutTable.IsLayoutClass(presentationClass))
                {
                    boxes.Add(new Box(presentationClass, false, null));
                    key += presentationClass + "\n";
                }
            }
        }
        else
        {
            key = pageLayoutName!;
        }

        if (_layouts.TryGetValue((page, key), out SlideLayout? layout))
        {
            return layout;
        }

        PlaceUnmoved(boxes, frames);
        layout = Create(page, boxes);
        _layouts.Add((page, key), layout);
        _document.Scope.Diagnostics.Report(DiagnosticDescriptors.LayoutSynthesizedFromPresentationPageLayout, location, deduplicationKey: "odf.layout:" + page.Name + ":" + key);
        return layout;
    }

    // The boxes of a style:presentation-page-layout; null when the name is not defined.
    private List<Box>? ReadBoxes(string name, DiagnosticLocation? location)
    {
        if (!_document.Index.TryFindResource(OdfNamespace.Style, "presentation-page-layout", name, OdfStyleSource.Styles, out OdfStyleResource resource))
        {
            _document.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.presentationlayout:" + name);
            return null;
        }

        var boxes = new List<Box>();
        SlideSize slide = _document.Presentation.SlideSize;
        foreach (OdfStyleElement child in resource.Element.Children)
        {
            if (!child.Is(OdfNamespace.Presentation, "placeholder") || child.GetAttribute(OdfNamespace.Presentation, "object") is not { } value)
            {
                continue;
            }

            string presentationClass = OdfPlaceholderMap.NormalizeObject(value.Trim(), out bool vertical);
            if (!OdfAutoLayoutTable.IsLayoutClass(presentationClass))
            {
                // A notes or handout page layout has boxes that no slide shows.
                continue;
            }

            Rect2D? bounds = null;
            if (ReadPosition(child, "x", slide.Width, resource.Location) is { } x
                && ReadPosition(child, "y", slide.Height, resource.Location) is { } y
                && ReadPosition(child, "width", slide.Width, resource.Location) is { } width
                && ReadPosition(child, "height", slide.Height, resource.Location) is { } height
                && width > Length.Zero && height > Length.Zero)
            {
                bounds = new Rect2D(x, y, width, height);
            }

            boxes.Add(new Box(presentationClass, vertical, bounds));
        }

        return boxes;
    }

    private Length? ReadPosition(OdfStyleElement box, string localName, Length reference, DiagnosticLocation? location)
    {
        string? text = box.GetAttribute(OdfNamespace.Svg, localName);
        if (!OdfLength.TryReadRelative(text, reference, _document.Scope, "svg:" + localName, location, out Length value))
        {
            return null;
        }

        if (value.IsCoordinate)
        {
            return value;
        }

        OdfValueSupport.ReportInvalid(_document.Scope, "svg:" + localName, location);
        return null;
    }

    // Takes the place of each placeholder that the slide shows where the producer put it.
    private static void PlaceUnmoved(List<Box> boxes, List<OdfDrawingItem> frames)
    {
        var layoutTypes = new PlaceholderType[boxes.Count];
        for (int i = 0; i < layoutTypes.Length; i++)
        {
            _ = OdfPlaceholderMap.TryGetType(boxes[i].Class, onTitleLayout: false, out layoutTypes[i]);
        }

        int[] pairs = PlaceholderReader.Pair(layoutTypes, TypesOf(frames));
        for (int i = 0; i < pairs.Length; i++)
        {
            if (pairs[i] >= 0 && frames[i].Placeholder is { UserTransformed: false, Bounds: { IsEmpty: false } shown })
            {
                boxes[pairs[i]] = boxes[pairs[i]] with { Bounds = shown };
            }
        }
    }

    private static PlaceholderType[] TypesOf(List<OdfDrawingItem> frames)
    {
        var types = new PlaceholderType[frames.Count];
        for (int i = 0; i < types.Length; i++)
        {
            types[i] = frames[i].Placeholder!.Type;
        }

        return types;
    }

    private SlideLayout Create(OdfMasterPage page, List<Box> boxes)
    {
        SlideMaster master = page.Master ?? throw new InvalidOperationException("The master page has no master yet.");
        Presentation presentation = _document.Presentation;
        var layout = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(layout);

        Rect2D title = BoundsOf(FindOnMaster(master, PlaceholderType.Title)) ?? PartOfPage(presentation.SlideSize, s_defaultTitle);
        Rect2D area = BoundsOf(FindOnMaster(master, PlaceholderType.Body)) ?? PartOfPage(presentation.SlideSize, s_defaultArea);

        // The row depends on which box is over which. When a box has no place, the row is the one with the boxes side by side.
        bool placed = !boxes.Exists(static box => box.Bounds is null);
        var listed = new AutoLayoutPlaceholder[boxes.Count];
        for (int i = 0; i < listed.Length; i++)
        {
            Rect2D bounds = placed ? boxes[i].Bounds!.Value : new Rect2D(new Length(2L * i), Length.Zero, new Length(1), new Length(1));
            listed[i] = new AutoLayoutPlaceholder(boxes[i].Class, bounds, boxes[i].Vertical);
        }

        AutoLayoutEntry row = OdfAutoLayoutTable.Select(listed);
        bool hasTitle = listed.Length > 0 && listed[0].Class == "title";
        for (int i = 0; i < listed.Length; i++)
        {
            listed[i] = listed[i] with { Bounds = boxes[i].Bounds ?? OdfAutoLayoutGeometry.Place(row, i, listed.Length, hasTitle, title, area) };
        }

        row = SetType(layout, listed);
        layout.Name = UniqueName(master, s_names[row.Token]);
        master.Layouts.AttachLast(layout);

        uint index = FirstContentIndex;
        foreach (AutoLayoutPlaceholder box in listed)
        {
            _ = OdfPlaceholderMap.TryGetType(box.Class, row.Id == OdfAutoLayoutTable.Title, out PlaceholderType type);
            bool isTitle = type is PlaceholderType.Title or PlaceholderType.CenteredTitle;
            AddPlaceholder(layout, page, new Placeholder(type, isTitle ? null : index++, box.Vertical ? PlaceholderOrientation.Vertical : PlaceholderOrientation.Horizontal), box.Bounds);
        }

        AddFooterItems(layout, master);
        return layout;
    }

    private static string UniqueName(SlideMaster master, string name)
    {
        string candidate = name;
        for (int number = 2; Exists(master, candidate); number++)
        {
            candidate = name + " " + number.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    private static bool Exists(SlideMaster master, string name)
    {
        foreach (SlideLayout layout in master.Layouts)
        {
            if (string.Equals(layout.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void AddPlaceholder(SlideLayout layout, OdfMasterPage page, Placeholder placeholder, Rect2D? bounds)
    {
        AutoShape shape = CreatePlaceholder(placeholder, bounds);
        if (placeholder.Orientation == PlaceholderOrientation.Vertical)
        {
            shape.EnsureTextBody().Properties.VerticalType = VerticalTextKind.EastAsianVertical;
        }

        ApplySubtitleStyle(shape, page);
        Attach(layout, shape);
    }

    /// <summary>Gives a subtitle of a layout the text style of the subtitle outline style, because the model has none for subtitles on the master (FR-ODP-055).</summary>
    /// <param name="shape">The placeholder.</param>
    /// <param name="page">The master page.</param>
    internal static void ApplySubtitleStyle(AutoShape shape, OdfMasterPage page)
    {
        if (shape.Placeholder?.Type == PlaceholderType.Subtitle && page.OutlineStyles is { Subtitle.IsEmpty: false } styles)
        {
            shape.EnsureTextBody().ListStyle.CopyFrom(styles.Subtitle, null);
        }
    }

    // The date, footer and slide number of the master, so that a slide can show them (they inherit position and text from the master).
    private static void AddFooterItems(SlideLayout layout, SlideMaster master)
    {
        foreach ((PlaceholderType type, uint index) in (ReadOnlySpan<(PlaceholderType, uint)>)
            [(PlaceholderType.DateTime, DateTimeIndex), (PlaceholderType.Footer, FooterIndex), (PlaceholderType.SlideNumber, SlideNumberIndex)])
        {
            if (FindOnMaster(master, type) is AutoShape source)
            {
                AutoShape copy = CreatePlaceholder(new Placeholder(type, index), null);
                Attach(layout, copy);
                HeaderFooterItems.CopyText(source, copy);
            }
        }
    }

    private static void LinkFrames(SlideLayout layout, OdfMasterPage page, List<OdfDrawingItem> frames)
    {
        var known = new List<Shape>();
        var types = new List<PlaceholderType>();
        foreach (Shape shape in layout.Shapes.Shapes)
        {
            if (shape.Placeholder is { } placeholder)
            {
                known.Add(shape);
                types.Add(placeholder.Type);
            }
        }

        int[] pairs = PlaceholderReader.Pair(types, TypesOf(frames));
        for (int i = 0; i < pairs.Length; i++)
        {
            Shape shape = frames[i].Shape;
            OdfPlaceholderFrame frame = frames[i].Placeholder!;
            PlaceholderType type = frame.Type;
            Shape counterpart;
            if (pairs[i] >= 0)
            {
                counterpart = known[pairs[i]];
            }
            else
            {
                // FR-ODP-091: the slide uses a placeholder that the layout lacks.
                AddPlaceholder(layout, page, new Placeholder(type, type == PlaceholderType.Title ? null : NextIndex(layout)), frame.Bounds);
                counterpart = layout.Shapes.Shapes[^1];
            }

            Placeholder parent = counterpart.Placeholder!.Value;
            if (type == PlaceholderType.Title)
            {
                type = parent.Type;
            }

            shape.Placeholder = new Placeholder(type, parent.Index, parent.Orientation, parent.Size);
            if (!frame.UserTransformed)
            {
                shape.DeclaredTransform = null;
            }
        }
    }

    private static uint NextIndex(SlideLayout layout)
    {
        uint next = FirstAddedIndex;
        foreach (Shape shape in layout.Shapes.Shapes)
        {
            if (shape.Placeholder is { } placeholder && placeholder.EffectiveIndex >= next && placeholder.EffectiveIndex != Placeholder.NoLayoutCounterpart)
            {
                next = placeholder.EffectiveIndex + 1;
            }
        }

        return next;
    }

    private readonly record struct Box(string Class, bool Vertical, Rect2D? Bounds);
}
