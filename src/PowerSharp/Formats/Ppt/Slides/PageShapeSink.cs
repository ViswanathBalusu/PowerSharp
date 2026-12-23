// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;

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

    /// <summary>Gets the slide master whose text styles the page follows, or <see langword="null"/>.</summary>
    internal SlideMaster? Master { get; init; }

    /// <inheritdoc/>
    public void OnShape(in PptShapeContext context)
    {
        Shape shape = context.Shape;
        if (FindPlaceholder(context) is { } atom && LayoutSynthesis.CreateMarker(atom.PlacementId, atom.Size, atom.Position, _kind) is { } marker)
        {
            shape.Placeholder = marker;
            _placeholders.Add(shape);
        }

        if (shape is not ITextBodyOwner owner)
        {
            return;
        }

        if (_kind == PageKind.Layout && shape.Placeholder is { } role)
        {
            ApplyLayoutStyle(_context, _styles, owner, role);
        }

        if (context.ClientTextbox is not { } box
            || TextSourceResolver.Resolve(context.Reader, box, Slide is null ? null : _context.DocumentReader, Slide?.TextBlocks ?? [], _context.Reporter) is not { } source)
        {
            return;
        }

        TextExtensions? extensions = context.ClientData is { } data ? TextExtensionMapper.ReadShape(context.Reader, data) : null;
        if (Slide is not null && source.OutlineIndex is { } index && _context.OutlineExtensions.TryGetValue((Slide.SlideId, index), out TextExtensions? outline))
        {
            extensions = outline;
        }

        TextBody body = TextBodyOwner.Ensure(owner);
        bool isFurniture = shape.Placeholder?.Type is PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber or PlaceholderType.Header;
        bool isMaster = _kind is PageKind.Master or PageKind.NotesMaster or PageKind.HandoutMaster;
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

    /// <summary>
    /// Finds what the shape stands for. PowerPoint 2007 and later write header and footer items of slides and notes pages as plain shapes, and
    /// placeholders that the format does not know as objects; the round-trip atoms say what they were (FR-PPT-070).
    /// </summary>
    private PptPlaceholderAtom? FindPlaceholder(in PptShapeContext context)
    {
        PptPlaceholderAtom? atom = context.Placeholder is { PlacementId: not PlaceholderMap.None } own ? own : null;
        if (context.ClientData is not { } data)
        {
            return atom;
        }

        foreach (RecordEntry child in context.Reader.Children(data))
        {
            bool isReplacement = child.Header.Type == (ushort)RecordType.RoundTripNewPlaceholderId12Atom;
            if ((!isReplacement && child.Header.Type != (ushort)RecordType.RoundTripHFPlaceholder12Atom)
                || !context.Reader.TryGetBody(child, 1, out ReadOnlySequence<byte> body))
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

    /// <summary>Removes the frames that the placeholders of the page inherit anyway; the page is bound to its layout or master.</summary>
    internal void DropInheritedFrames()
    {
        foreach (Shape shape in _placeholders)
        {
            _ = LayoutSynthesis.DropInheritedFrame(shape);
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
