// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Masters;

/// <summary>
/// Makes the layouts that a binary presentation does not have: one per master, <c>geom</c> and placeholder set that its slides use (spec 22 section 6.6,
/// FR-PPT-067), and links the placeholders of the slides to them (FR-PPT-070).
/// </summary>
/// <remarks>
/// A layout placeholder that lies where the master has it declares no bounds and inherits them, as in the files of PowerPoint. The date, footer and slide
/// number placeholders of the master get counterparts with the indexes 10, 11 and 12, which are the ones PowerPoint gives them; every other placeholder has its
/// place in <c>rgPlaceholderTypes</c> as its index, which is the position a <c>PlaceholderAtom</c> of the slide names.
/// </remarks>
internal sealed class LayoutSynthesis
{
    /// <summary>The number of entries of <c>rgPlaceholderTypes</c>.</summary>
    internal const int PlaceholderTypeCount = 8;

    /// <summary>The layout index of the date placeholder; the footer and the slide number follow.</summary>
    internal const uint DateIndex = 10;

    private const uint FooterIndex = 11;
    private const uint SlideNumberIndex = 12;

    private readonly Dictionary<LayoutKey, SlideLayout> _layouts = [];
    private readonly Dictionary<SlideMaster, SlideLayout> _titleLayouts = new(ReferenceEqualityComparer.Instance);
    private readonly long _slideWidth;
    private readonly long _slideHeight;
    private readonly long _maxLayouts;
    private readonly DiagnosticsReporter _reporter;

    /// <summary>Starts the synthesis of one load.</summary>
    /// <param name="slideWidth">The width of the slides in master units.</param>
    /// <param name="slideHeight">The height of the slides in master units.</param>
    /// <param name="maxLayoutsPerMaster">The limit <c>MaxLayoutsPerMaster</c>.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal LayoutSynthesis(long slideWidth, long slideHeight, long maxLayoutsPerMaster, DiagnosticsReporter reporter)
    {
        _slideWidth = slideWidth;
        _slideHeight = slideHeight;
        _maxLayouts = maxLayoutsPerMaster;
        _reporter = reporter;
    }

    /// <summary>Gets or sets what is done with a new placeholder of a layout before its frame is compared with that of the master.</summary>
    internal Action<SlideMaster, AutoShape>? PlaceholderCreated { get; set; }

    /// <summary>Makes the layout of a title master the title layout of its master.</summary>
    /// <param name="master">The master.</param>
    /// <param name="layout">The layout, which is attached to the master.</param>
    /// <returns><see langword="false"/> when the master has a title master already; the first one stays.</returns>
    internal bool RegisterTitleLayout(SlideMaster master, SlideLayout layout)
    {
        return _titleLayouts.TryAdd(master, layout);
    }

    /// <summary>Gets the layout that a title master became.</summary>
    /// <param name="master">The master.</param>
    /// <returns>The layout, or <see langword="null"/>.</returns>
    internal SlideLayout? GetTitleLayout(SlideMaster master)
    {
        return _titleLayouts.GetValueOrDefault(master);
    }

    /// <summary>Attaches a layout to a master under the limit <c>MaxLayoutsPerMaster</c>.</summary>
    /// <param name="master">The master.</param>
    /// <param name="layout">The detached layout, which has its ID.</param>
    /// <exception cref="ResourceLimitExceededException">The master has as many layouts as the limit allows.</exception>
    internal void Attach(SlideMaster master, SlideLayout layout)
    {
        PptLimits.Require(_reporter, LimitIds.MaxLayoutsPerMaster, _maxLayouts, master.Layouts.Count + 1L);
        master.Layouts.AttachLast(layout);
    }

    /// <summary>Finds or makes the layout of a slide.</summary>
    /// <param name="master">The master of the slide.</param>
    /// <param name="geometry">The <c>geom</c> value.</param>
    /// <param name="placeholderTypes">The entries of <c>rgPlaceholderTypes</c>.</param>
    /// <returns>The layout, attached to the master.</returns>
    /// <exception cref="ResourceLimitExceededException">The master would get more layouts than <c>MaxLayoutsPerMaster</c>.</exception>
    internal SlideLayout GetOrCreate(SlideMaster master, uint geometry, ReadOnlySpan<byte> placeholderTypes)
    {
        ReadOnlySpan<byte> used = placeholderTypes[..Math.Min(placeholderTypes.Length, PlaceholderTypeCount)].TrimEnd(PlaceholderMap.None);
        SlideLayoutRow? row = SlideLayoutMap.Find(geometry, used);
        if (row is null && !Enum.IsDefined((PptSlideGeometry)geometry))
        {
            row = SlideLayoutMap.Find(SlideLayoutType.Blank);
        }

        if (row is { Type: SlideLayoutType.Title } && GetTitleLayout(master) is { } title)
        {
            return title;
        }

        LayoutKey key = row is not null
            ? new LayoutKey(master, row.Type, 0, 0)
            : new LayoutKey(master, SlideLayoutType.Custom, geometry, Pack(used));
        if (_layouts.TryGetValue(key, out SlideLayout? existing))
        {
            return existing;
        }

        SlideLayout layout = row is not null
            ? Create(master, row.Geometry, row.Type, row.Name, row.Placeholders)
            : Create(master, (PptSlideGeometry)geometry, SlideLayoutType.Custom, "Custom Layout", used);
        _layouts.Add(key, layout);
        return layout;
    }

    /// <summary>Gives a master that no slide uses a blank layout, because every master of the model has one (INV-DOM-3).</summary>
    /// <param name="master">The master.</param>
    internal void EnsureLayout(SlideMaster master)
    {
        if (master.Layouts.Count == 0)
        {
            _ = GetOrCreate(master, (uint)PptSlideGeometry.Blank, []);
        }
    }

    /// <summary>Gives the marker of a placeholder of a slide, a layout or a master.</summary>
    /// <param name="placementId">The <c>PlaceholderEnum</c> value.</param>
    /// <param name="size">The size byte.</param>
    /// <param name="position">The position in <c>rgPlaceholderTypes</c>; negative for a placeholder without a counterpart on the layout.</param>
    /// <param name="page">The kind of the page.</param>
    /// <returns>The marker, or <see langword="null"/> when the ID is not one of a placeholder.</returns>
    internal static Placeholder? CreateMarker(byte placementId, byte size, int position, PageKind page)
    {
        if (!PlaceholderMap.TryGet(placementId, out PlaceholderType type, out PlaceholderOrientation orientation))
        {
            return null;
        }

        uint? index = type switch
        {
            PlaceholderType.DateTime when page is PageKind.Slide or PageKind.Layout => DateIndex,
            PlaceholderType.Footer when page is PageKind.Slide or PageKind.Layout => FooterIndex,
            PlaceholderType.SlideNumber when page is PageKind.Slide or PageKind.Layout => SlideNumberIndex,
            _ when position < 0 => page == PageKind.Slide ? Placeholder.NoLayoutCounterpart : null,

            // Position 0 is the title, whose index is not written; a page without a title starts with its first object there.
            _ when position == 0 => null,
            _ => (uint)position,
        };
        return new Placeholder(type, index, orientation, PlaceholderMap.ToSize(size));
    }

    /// <summary>Tells whether a declared frame is another one after the rounding of the binary format.</summary>
    /// <param name="declared">The declared frame.</param>
    /// <param name="frame">The other frame.</param>
    /// <returns><see langword="true"/> when both are the same place and size.</returns>
    internal static bool IsNear(DeclaredTransform declared, ShapeFrame frame)
    {
        // A master unit is 1587.5 EMU; the size is the difference of two rounded numbers.
        const long Tolerance = 1588;
        return declared is { Offset: { } offset, Extent: { } extent }
            && Math.Abs(offset.X.Emu - frame.Offset.X.Emu) <= Tolerance
            && Math.Abs(offset.Y.Emu - frame.Offset.Y.Emu) <= Tolerance
            && Math.Abs(extent.Width.Emu - frame.Extent.Width.Emu) <= Tolerance
            && Math.Abs(extent.Height.Emu - frame.Extent.Height.Emu) <= Tolerance;
    }

    /// <summary>Removes the frame of a placeholder that is the one it inherits anyway (spec 22 section 6.6 rule 4).</summary>
    /// <param name="shape">The shape, on a page that is bound to its layout or master.</param>
    /// <param name="isExact"><see langword="false"/> when the inherited frame is not rounded to the units of the binary format as the one of the shape is.</param>
    /// <returns><see langword="true"/> when the frame was removed.</returns>
    internal static bool DropInheritedFrame(Shape shape, bool isExact = true)
    {
        if (shape is GroupShape || shape.Placeholder is null || shape.DeclaredTransform is not { } declared || shape.ExplainPlaceholderBinding().Parent is null)
        {
            return false;
        }

        shape.DeclaredTransform = null;
        ShapeFrame inherited = shape.GetEffectiveFrame().Value;
        if ((isExact ? declared.Offset == inherited.Offset && declared.Extent == inherited.Extent : IsNear(declared, inherited))
            && (declared.Rotation ?? default) == inherited.Rotation
            && (declared.FlipHorizontal ?? false) == inherited.FlipHorizontal
            && (declared.FlipVertical ?? false) == inherited.FlipVertical)
        {
            return true;
        }

        shape.DeclaredTransform = declared;
        return false;
    }

    private SlideLayout Create(SlideMaster master, PptSlideGeometry geometry, SlideLayoutType type, string name, ReadOnlySpan<byte> placeholders)
    {
        var layout = new SlideLayout(master.HomePresentation) { LayoutType = type, Name = name };
        _ = master.HomePresentation.PageIds.AssignNewId(layout);
        Attach(master, layout);

        // Without a title or a body on the master, PowerPoint's own masters give the best guess; both are inside every slide.
        MasterRect title = FindRect(master, PlaceholderType.Title) ?? Fraction(0.06875, 0.053241, 0.93125, 0.246528);
        MasterRect body = FindRect(master, PlaceholderType.Body) ?? Fraction(0.06875, 0.266204, 0.93125, 0.900694);
        Span<MasterRect> rects = stackalloc MasterRect[AutoLayoutRules.MaxPlaceholders];
        int count = AutoLayoutRules.Compute(geometry, _slideWidth, _slideHeight, title, body, rects);
        for (int i = 0; i < placeholders.Length; i++)
        {
            byte size = SizeOf(geometry, i, placeholders.Length);
            if (CreateMarker(placeholders[i], size, i, PageKind.Layout) is { } marker)
            {
                AddPlaceholder(master, layout, marker, i < count ? rects[i] : null, null);
            }
        }

        AddHeaderFooterItems(master, layout);
        _reporter.Report(
            DiagnosticDescriptors.LayoutThemeOrDerivedMasterSynthesized,
            default(DiagnosticLocation),
            default,
            string.Create(CultureInfo.InvariantCulture, $"layout '{name}' of {master.DiagnosticName}"));
        return layout;
    }

    /// <summary>Gives a layout the date, footer and slide number of its master, with the first indexes that are free.</summary>
    /// <param name="master">The master.</param>
    /// <param name="layout">The layout, which has its other placeholders.</param>
    internal void AddHeaderFooterItems(SlideMaster master, SlideLayout layout)
    {
        uint first = FirstHeaderFooterIndex(layout);
        foreach (Shape item in master.Shapes.Shapes)
        {
            if (item.Placeholder is { Type: PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber } marker)
            {
                AddPlaceholder(master, layout, marker with { Index = first + OffsetOf(marker.Type) }, null, item);
            }
        }
    }

    /// <summary>Finds the index of the first header and footer item of a layout: 10, or the one behind the last other placeholder when that has 10 or more.</summary>
    /// <param name="layout">The layout, which has its other placeholders.</param>
    /// <returns>The index of the date; the footer and the slide number follow.</returns>
    internal static uint FirstHeaderFooterIndex(SlideLayout layout)
    {
        uint first = DateIndex;
        foreach (Shape shape in layout.Shapes.Shapes)
        {
            if (shape.Placeholder is { Index: { } index } && index >= first && index < Placeholder.NoLayoutCounterpart)
            {
                first = index + 1;
            }
        }

        return first;
    }

    /// <summary>Gives the place of a header and footer item behind the date.</summary>
    /// <param name="type">The type of the item.</param>
    /// <returns>0 to 2.</returns>
    internal static uint OffsetOf(PlaceholderType type)
    {
        return type switch
        {
            PlaceholderType.DateTime => 0,
            PlaceholderType.Footer => FooterIndex - DateIndex,
            _ => SlideNumberIndex - DateIndex,
        };
    }

    private void AddPlaceholder(SlideMaster master, SlideLayout layout, Placeholder marker, MasterRect? rect, Shape? source)
    {
        var shape = new AutoShape { Placeholder = marker };
        if (rect is { } bounds)
        {
            shape.DeclaredTransform = new DeclaredTransform(
                MasterUnits.ToPoint(bounds.Left, bounds.Top),
                new Size2D(MasterUnits.ToLength(bounds.Width), MasterUnits.ToLength(bounds.Height)),
                null,
                null,
                null);
        }

        layout.Shapes.Shapes.Add(shape);
        shape.Name = NameOf(marker) + " " + (shape.Id > 0 ? shape.Id - 1 : 0).ToString(CultureInfo.InvariantCulture);
        _ = TextBodyOwner.Ensure(shape);
        if (source is not null)
        {
            HeaderFooterItems.CopyText(source, shape);
        }

        PlaceholderCreated?.Invoke(master, shape);
        _ = DropInheritedFrame(shape);
    }

    private static string NameOf(Placeholder marker)
    {
        return marker.Type switch
        {
            PlaceholderType.Title or PlaceholderType.CenteredTitle => "Title",
            PlaceholderType.Subtitle => "Subtitle",
            PlaceholderType.Body => "Text Placeholder",
            PlaceholderType.Object => "Content Placeholder",
            PlaceholderType.Chart => "Chart Placeholder",
            PlaceholderType.Table => "Table Placeholder",
            PlaceholderType.ClipArt => "Online Image Placeholder",
            PlaceholderType.Diagram => "SmartArt Placeholder",
            PlaceholderType.Media => "Media Placeholder",
            PlaceholderType.Picture => "Picture Placeholder",
            _ => HeaderFooterItems.DisplayName(marker.Type),
        };
    }

    // The sizes of the layouts that PowerPoint makes for the geometries.
    private static byte SizeOf(PptSlideGeometry geometry, int position, int count)
    {
        const byte Full = 0;
        const byte Half = 1;
        const byte Quarter = 2;
        return geometry switch
        {
            PptSlideGeometry.FourObjects => Quarter,
            _ when position == 0 => Full,
            PptSlideGeometry.TwoColumns or PptSlideGeometry.TwoRows or PptSlideGeometry.VerticalTwoRows => Half,
            PptSlideGeometry.ColumnTwoRows => position == 1 ? Half : Quarter,
            PptSlideGeometry.TwoRowsColumn or PptSlideGeometry.TwoColumnsRow => position == count - 1 ? Half : Quarter,
            _ => Full,
        };
    }

    private static MasterRect? FindRect(SlideMaster master, PlaceholderType type)
    {
        foreach (Shape shape in master.Shapes.Shapes)
        {
            if (shape.Placeholder is { } marker && marker.Type == type && shape.DeclaredTransform is { Offset: { } offset, Extent: { } extent })
            {
                (long x, long y) = MasterUnits.FromPoint(offset);
                return new MasterRect(x, y, x + MasterUnits.FromLength(extent.Width), y + MasterUnits.FromLength(extent.Height));
            }
        }

        return null;
    }

    private MasterRect Fraction(double left, double top, double right, double bottom)
    {
        return new MasterRect((long)(_slideWidth * left), (long)(_slideHeight * top), (long)(_slideWidth * right), (long)(_slideHeight * bottom));
    }

    private static ulong Pack(ReadOnlySpan<byte> placeholders)
    {
        ulong value = 0;
        foreach (byte placeholder in placeholders)
        {
            value = (value << 8) | placeholder;
        }

        return value;
    }

    private readonly record struct LayoutKey(SlideMaster Master, SlideLayoutType Type, uint Geometry, ulong Placeholders);
}
