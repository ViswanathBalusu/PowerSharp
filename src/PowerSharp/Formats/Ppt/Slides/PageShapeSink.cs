// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.Media;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Slides;

/// <summary>
/// Gives the shapes of a page their placeholder markers and their text (FR-PPT-069, FR-PPT-070, FR-PPT-090, FR-PPT-400) as the drawing reader finds them.
/// </summary>
internal sealed class PageShapeSink : IPptShapeSink
{
    private readonly PptLoadContext _context;
    private readonly PageKind _kind;
    private readonly MasterTextStyleSet _styles;
    private readonly TextPageContext _page;
    private readonly List<Shape> _placeholders = [];
    private readonly HashSet<Shape> _bound = new(ReferenceEqualityComparer.Instance);
    private readonly List<(Shape Shape, int Behind)> _joined = [];
    private readonly List<AnimatedShape> _animated = [];
    private uint? _firstItemIndex;
    private int _refused;

    /// <summary>Initializes the sink of a page.</summary>
    /// <param name="context">The load.</param>
    /// <param name="kind">The kind of the page.</param>
    /// <param name="styles">The text styles that the page follows.</param>
    /// <param name="page">The values of fields on the page.</param>
    internal PageShapeSink(PptLoadContext context, PageKind kind, MasterTextStyleSet styles, TextPageContext page)
    {
        _context = context;
        _kind = kind;
        _styles = styles;
        _page = page;
    }

    /// <summary>Gets the slide list entry of the page, whose outline holds the text of its placeholders, or <see langword="null"/>.</summary>
    internal SlideListEntry? Slide { get; init; }

    /// <summary>Gets the layout of the slide, or <see langword="null"/>.</summary>
    internal SlideLayout? SlideLayout { get; init; }

    /// <summary>Gets the slide master whose text styles the page follows, or <see langword="null"/>.</summary>
    internal SlideMaster? Master { get; init; }

    /// <summary>Gets the layout whose XML has its placeholders already, so that only its header and footer items and its other shapes are read.</summary>
    internal SlideLayout? RoundTripLayout { get; init; }

    /// <inheritdoc/>
    public bool Accepts(RecordReader reader, OfficeArtShape source, PptClientData contents)
    {
        bool isAccepted = RoundTripLayout is null
            || FindPlaceholder(reader, source.ClientData, contents.Placeholder) is not { } atom
            || (PlaceholderMap.TryGet(atom.PlacementId, out PlaceholderType type, out _) && IsHeaderFooterItem(type));
        _refused += isAccepted ? 0 : 1;
        return isAccepted;
    }

    /// <inheritdoc/>
    public void OnShape(in PptShapeContext context)
    {
        Shape shape = context.Shape;
        AddAnimation(context);
        if (RoundTripLayout is not null)
        {
            _joined.Add((shape, _refused));
        }

        if (context.Contents.Tags is { } tags)
        {
            ProgTagMapper.Apply(context.Reader, tags, shape, () => shape.CustomData.Tags, _context.Reporter);
        }

        if (FindPlaceholder(context.Reader, context.ClientData, context.Placeholder) is { } atom
            && LayoutSynthesis.CreateMarker(atom.PlacementId, atom.Size, atom.Position, _kind) is { } marker)
        {
            shape.Placeholder = BindToLayout(marker, shape);
            _placeholders.Add(shape);
        }

        if (context.ClientData is { } client)
        {
            if (context.IsRoundTrip)
            {
                // The binary shape has the same actions, and they lead to the slides and sounds of this file.
                shape.ClickAction = null;
                shape.HoverAction = null;
            }

            ReadActions(context.Reader, client, shape);
        }

        if (shape is not ITextBodyOwner owner)
        {
            return;
        }

        if (_kind == PageKind.Layout && !context.IsRoundTrip && shape.Placeholder is { } role)
        {
            ApplyLayoutStyle(_context, _styles, owner, role);
        }

        if (context.ClientTextbox is not { } box
            || TextSourceResolver.Resolve(context.Reader, box, Slide is null ? null : _context.DocumentReader, Slide?.TextBlocks ?? [], _context.Reporter) is not { } source)
        {
            return;
        }

        TextExtensions? extensions = context.TextData is { } data ? TextExtensionMapper.ReadShape(context.Reader, data) : null;
        if (Slide is not null && source.OutlineIndex is { } index && _context.OutlineExtensions.TryGetValue((Slide.SlideId, index), out TextExtensions? outline))
        {
            extensions = outline;
        }

        bool isMaster = _kind is PageKind.Master or PageKind.NotesMaster or PageKind.HandoutMaster;
        bool isFurniture = shape.Placeholder is { } placeholder && IsHeaderFooterItem(placeholder.Type);
        if (context.IsRoundTrip && owner.TextBody is { } text)
        {
            if (isFurniture)
            {
                // The paragraphs in the DrawingML of dates, footers and slide numbers repeat all that they inherit, so they come from the binary text as in PowerPoint.
                _context.Filler.Fill(text, source, _page, _styles.Table, extensions);
                if (isMaster || _kind == PageKind.Layout)
                {
                    TextPropertySets.PromoteFirstParagraph(text);
                }

                return;
            }

            var binary = new TextBody();
            _context.Filler.Fill(binary, source, _page, _styles.Table, extensions);
            if (!ShapeRoundTripMapper.TryMergeText(text, binary))
            {
                DocumentReports.Report(_context.Reporter, DiagnosticDescriptors.RoundTripRecordOrMetroBlobChecksum, source.Offset, "text");
                _context.Presentation.PptShapePackages?.Doubt(shape);
                _context.Filler.Fill(text, source, _page, _styles.Table, extensions);
            }

            return;
        }

        TextBody body = TextBodyOwner.Ensure(owner);
        if ((shape.Placeholder is null || isMaster)
            && MasterStyleSelector.Select(_kind, shape.Placeholder?.Type, isTableCell: false) == TextStyleSelection.PresentationDefault
            && StyleOf(TextTables.GetBaseType((PptTextType)source.TextType)) is { } style)
        {
            _context.FreeStyles.Apply(style, body.ListStyle);
        }
        else if (_kind == PageKind.Slide
            && shape.Placeholder is not null
            && (PptTextType)source.TextType is >= PptTextType.CenterBody and var type
            && _styles.Has(type)
            && shape.ExplainPlaceholderBinding().Parent is null)
        {
            // The layout has no placeholder that could declare the style of this type.
            _styles.Apply(type, body.ListStyle, _context.Text, _context.Defaults.Pictures);
        }

        _context.Filler.Fill(body, source, _page, _styles.Table, extensions);
        if (isFurniture && (isMaster || _kind == PageKind.Layout))
        {
            TextPropertySets.PromoteFirstParagraph(body);
        }
    }

    /// <inheritdoc/>
    public void OnCell(RecordReader reader, OfficeArtShape source, TableCell cell, bool isRoundTrip)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(cell);
        if (source.ClientTextbox is not { } box || (isRoundTrip && (cell.TextBody is null || DrawingReader.Find(reader, box, RecordType.InteractiveInfo) is null)))
        {
            return;
        }

        if (TextSourceResolver.Resolve(reader, box, Slide is null ? null : _context.DocumentReader, Slide?.TextBlocks ?? [], _context.Reporter) is not { } text)
        {
            return;
        }

        TextExtensions? extensions = source.ClientData is { } data ? TextExtensionMapper.ReadShape(reader, data) : null;
        if (isRoundTrip)
        {
            // The links of the DrawingML lead out of its package; those of the binary text lead to the slides of this file.
            var binary = new TextBody();
            _context.Filler.Fill(binary, text, _page, _styles.Table, extensions);
            _ = ShapeRoundTripMapper.TryMergeText(cell.TextBody!, binary);
            return;
        }

        TextBody body = cell.EnsureTextBody();
        if (MasterStyleSelector.Select(_kind, null, isTableCell: true) == TextStyleSelection.PresentationDefault && StyleOf(PptTextType.Other) is { } style)
        {
            _context.FreeStyles.Apply(style, body.ListStyle);
        }

        _context.Filler.Fill(body, text, _page, _styles.Table, extensions);
    }

    private void AddAnimation(in PptShapeContext context)
    {
        byte[]? atom = null;
        if (context.Contents.Animation is { } record
            && DocumentReports.TryFindAtom(
                context.Reader, record, (ushort)RecordType.AnimationInfoAtom, LegacyAnimationAtom.Length, out _, out ReadOnlySequence<byte> body))
        {
            atom = body.Slice(0, LegacyAnimationAtom.Length).ToArray();
        }

        if (atom is not null || context.Shape is MediaFrame)
        {
            _animated.Add(new AnimatedShape(context.Shape, context.ShapeId, atom));
        }
    }

    private static bool IsHeaderFooterItem(PlaceholderType type)
    {
        return type is PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber or PlaceholderType.Header;
    }

    // The header and footer items of a layout that PowerPoint keeps have the indexes behind its other placeholders, and slides use the same ones.
    private Placeholder BindToLayout(Placeholder marker, Shape shape)
    {
        if (!IsHeaderFooterItem(marker.Type))
        {
            return SlideLayout is { } layoutOfSlide && _context.IsRoundTripLayout(layoutOfSlide) ? FindCounterpart(marker, shape, layoutOfSlide) : marker;
        }

        if (RoundTripLayout is { } layout)
        {
            _firstItemIndex ??= LayoutSynthesis.FirstHeaderFooterIndex(layout);
            return marker with { Index = _firstItemIndex + LayoutSynthesis.OffsetOf(marker.Type) };
        }

        if (SlideLayout is { } own)
        {
            foreach (Shape item in own.Shapes.Shapes)
            {
                if (item.Placeholder is { } role && role.Type == marker.Type)
                {
                    return marker with { Index = role.Index };
                }
            }
        }

        return marker;
    }

    // A slide does not say which placeholder of its layout an object fills. The one at the same place does, or else the next one of the kind.
    private Placeholder FindCounterpart(Placeholder marker, Shape shape, SlideLayout layout)
    {
        Shape? best = null;
        int bestScore = 0;
        foreach (Shape candidate in layout.Shapes.Shapes)
        {
            if (candidate.Placeholder is not { } role || IsHeaderFooterItem(role.Type) || IsTitle(role.Type) != IsTitle(marker.Type) || _bound.Contains(candidate))
            {
                continue;
            }

            int score = 1
                + (role.Type == marker.Type ? 1 : 0)
                + (shape.DeclaredTransform is { } declared && LayoutSynthesis.IsNear(declared, candidate.GetEffectiveFrame().Value) ? 2 : 0);
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }

        if (best is null)
        {
            return marker with { Index = Placeholder.NoLayoutCounterpart };
        }

        _ = _bound.Add(best);
        return best.Placeholder!.Value;
    }

    private static bool IsTitle(PlaceholderType type)
    {
        return type is PlaceholderType.Title or PlaceholderType.CenteredTitle;
    }

    private void ReadActions(RecordReader reader, in RecordEntry clientData, Shape shape)
    {
        foreach (RecordEntry child in reader.Children(clientData))
        {
            if (child.Header.Type != (ushort)RecordType.InteractiveInfo || !child.Header.IsContainer || _context.Actions.Map(reader, child) is not { } link)
            {
                continue;
            }

            if (child.Header.Instance == 0)
            {
                shape.ClickAction ??= link;
            }
            else
            {
                shape.HoverAction ??= link;
            }
        }
    }

    /// <summary>
    /// Finds what the shape stands for. PowerPoint 2007 and later write header and footer items of slides and notes pages as plain shapes, and
    /// placeholders that the format does not know as objects; the round-trip atoms say what they were (FR-PPT-070).
    /// </summary>
    private PptPlaceholderAtom? FindPlaceholder(RecordReader reader, RecordEntry? clientData, PptPlaceholderAtom? placeholder)
    {
        PptPlaceholderAtom? atom = placeholder is { PlacementId: not PlaceholderMap.None } own ? own : null;
        if (clientData is not { } data)
        {
            return atom;
        }

        foreach (RecordEntry child in reader.Children(data))
        {
            bool isReplacement = child.Header.Type == (ushort)RecordType.RoundTripNewPlaceholderId12Atom;
            if ((!isReplacement && child.Header.Type != (ushort)RecordType.RoundTripHFPlaceholder12Atom)
                || !reader.TryGetBody(child, 1, out ReadOnlySequence<byte> body))
            {
                continue;
            }

            byte id = body.FirstSpan[0];
            if (isReplacement && atom is { } replaced && id is PlaceholderMap.VerticalObject or PlaceholderMap.Picture)
            {
                return replaced with { PlacementId = id };
            }

            if (!isReplacement && atom is null && id is >= PlaceholderMap.Date and <= PlaceholderMap.Header)
            {
                // The sizes are those that PowerPoint gives the items of its masters.
                return new PptPlaceholderAtom(FindPosition(id), id, id == PlaceholderMap.Date ? (byte)1 : (byte)2);
            }
        }

        return atom;
    }

    // An item of a notes page has the index of its counterpart on the notes master; those of slides have fixed ones.
    private int FindPosition(byte placementId)
    {
        if (_kind == PageKind.NotesSlide
            && _context.Presentation.NotesMaster is { } master
            && PlaceholderMap.TryGet(placementId, out PlaceholderType type, out _))
        {
            foreach (Shape shape in master.Shapes.Shapes)
            {
                if (shape.Placeholder is { } role && role.Type == type)
                {
                    return (int)(role.Index ?? 0);
                }
            }
        }

        return -1;
    }

    /// <summary>Gets the shapes with animation settings, and the media, in the order of the drawing.</summary>
    internal IReadOnlyList<AnimatedShape> Animated => _animated;

    /// <summary>Puts the shapes that the XML of a layout leaves out where the drawing of the content master has them among the placeholders.</summary>
    internal void RestoreLayoutOrder()
    {
        if (RoundTripLayout is null || _joined.Count == 0 || _joined[0].Behind == _refused)
        {
            return;
        }

        ShapeCollection shapes = RoundTripLayout.Shapes.Shapes;
        var joined = new Dictionary<Shape, int>(ReferenceEqualityComparer.Instance);
        foreach ((Shape shape, int behind) in _joined)
        {
            _ = joined.TryAdd(shape, behind);
        }

        // The placeholders of the drawing are the title and the body of the main master, whatever the layout has. A shape in front of one of them stands behind as many placeholders of the
        // XML; one behind the last of them is behind all.
        int placeholders = 0;
        var order = new List<(Shape Shape, int Key)>();
        foreach (Shape shape in shapes)
        {
            order.Add((shape, !joined.TryGetValue(shape, out int behind) ? 2 * ++placeholders : behind == _refused ? int.MaxValue : (2 * behind) + 1));
        }

        int place = 0;
        foreach ((Shape shape, _) in order.OrderBy(static item => item.Key))
        {
            int from = place;
            while (!ReferenceEquals(shapes[from], shape))
            {
                from++;
            }

            if (from != place)
            {
                shapes.Move(from, place);
            }

            place++;
        }
    }

    /// <summary>Removes the frames that the placeholders of the page inherit anyway; the page is bound to its layout or master.</summary>
    internal void DropInheritedFrames()
    {
        bool isExact = SlideLayout is not { } layout || !_context.IsRoundTripLayout(layout);
        foreach (Shape shape in _placeholders)
        {
            _ = LayoutSynthesis.DropInheritedFrame(shape, isExact);
        }
    }

    private ListStyle? StyleOf(PptTextType type)
    {
        return type switch
        {
            PptTextType.Title => Master?.TextStyles.Title,
            PptTextType.Body => Master?.TextStyles.Body,
            PptTextType.Notes => _context.Presentation.NotesMaster?.NotesStyle,
            _ => Master?.TextStyles.Other,
        };
    }

    /// <summary>
    /// Declares the styles of the text types 5 to 8 in the list style of a layout placeholder (FR-PPT-110): the centered title and body of a title layout,
    /// and the half and quarter bodies of layouts with several.
    /// </summary>
    /// <param name="context">The load.</param>
    /// <param name="styles">The styles of the master.</param>
    /// <param name="owner">The placeholder.</param>
    /// <param name="marker">Its marker.</param>
    internal static void ApplyLayoutStyle(PptLoadContext context, MasterTextStyleSet styles, ITextBodyOwner owner, Placeholder marker)
    {
        PptTextType? type = marker.Type switch
        {
            PlaceholderType.CenteredTitle => PptTextType.CenterTitle,
            PlaceholderType.Subtitle => PptTextType.CenterBody,
            PlaceholderType.Body or PlaceholderType.Object when marker.Size == PlaceholderSize.Half => PptTextType.HalfBody,
            PlaceholderType.Body or PlaceholderType.Object when marker.Size == PlaceholderSize.Quarter => PptTextType.QuarterBody,
            _ => null,
        };
        if (type is { } value && styles.Has(value))
        {
            styles.Apply(value, TextBodyOwner.Ensure(owner).ListStyle, context.Text, context.Defaults.Pictures);
        }
    }
}
