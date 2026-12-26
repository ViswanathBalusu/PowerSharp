// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Media;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>How a summary zoom places its items.</summary>
/// <remarks>Maps to <c>psuz:gridLayout</c> and <c>psuz:fixedLayout</c> ([MS-PPTX]).</remarks>
public enum SummaryZoomLayout
{
    /// <summary>The items are laid out in a grid.</summary>
    /// <remarks>Maps to <c>psuz:gridLayout</c> ([MS-PPTX]).</remarks>
    Grid = 0,

    /// <summary>The items stay where they are.</summary>
    /// <remarks>Maps to <c>psuz:fixedLayout</c> ([MS-PPTX]).</remarks>
    Fixed = 1,
}

/// <summary>A zoom with one item per section (<c>…/powerpoint/2016/summaryzoom</c>, FR-MED-162).</summary>
/// <remarks>Maps to <c>psuz:summaryZm</c> ([MS-PPTX]).</remarks>
public sealed class SummaryZoomFrame : GraphicFrame, IDetachedCopy
{
    private readonly ItemList _items;
    private SummaryZoomLayout _layout;

    internal SummaryZoomFrame()
        : base(GraphicDataUriTable.SummaryZoomUri)
    {
        _items = new ItemList(this);
    }

    /// <summary>Gets <see cref="ShapeKind.SummaryZoom"/>.</summary>
    /// <remarks>Maps to <c>psuz:summaryZm</c> ([MS-PPTX]).</remarks>
    public override ShapeKind Kind => ShapeKind.SummaryZoom;

    /// <summary>Gets or sets the layout.</summary>
    /// <remarks>Maps to <c>psuz:gridLayout</c> and <c>psuz:fixedLayout</c> ([MS-PPTX]).</remarks>
    public SummaryZoomLayout Layout
    {
        get => _layout;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            ModelProperty.Set(this, ref _layout, value);
            ArrangeItems();
        }
    }

    /// <summary>Gets the items in order.</summary>
    /// <remarks>Maps to <c>psuz:summaryZmObj</c> ([MS-PPTX]).</remarks>
    public IReadOnlyList<SummaryZoomItem> Items => _items;

    /// <summary>Adds an item for a section at the end. Its bounds are empty until they are set.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException">The section is of another presentation or has an item already.</exception>
    /// <exception cref="InvalidOperationException">The zoom has 1,000 items already.</exception>
    /// <remarks>Maps to <c>psuz:summaryZmObj</c> ([MS-PPTX]).</remarks>
    public SummaryZoomItem AddItem(Section section)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (Presentation is { } presentation && !ReferenceEquals(section.HomePresentation, presentation))
        {
            throw new ArgumentException("The section is not in the presentation of the zoom.", nameof(section));
        }

        if (Find(section) is not null)
        {
            throw new ArgumentException("The summary zoom has an item for the section already.", nameof(section));
        }

        if (_items.Count >= MediaLimits.MaxSummaryZoomItems)
        {
            throw new InvalidOperationException("A summary zoom has at most 1,000 items.");
        }

        return Attach(section);
    }

    // Also the way of setSummaryZoomSections, which adds the new items before it removes the old ones and checked the count before.
    internal SummaryZoomItem Attach(Section section)
    {
        var item = new SummaryZoomItem(section);
        _items.AttachLast(item);
        ArrangeItems();
        return item;
    }

    /// <summary>Removes an item.</summary>
    /// <param name="item">The item.</param>
    /// <exception cref="ArgumentException">The item is not of this zoom.</exception>
    /// <exception cref="InvalidOperationException">It is the last item: a summary zoom has at least one.</exception>
    /// <remarks>Maps to <c>psuz:summaryZmObj</c> ([MS-PPTX]).</remarks>
    public void RemoveItem(SummaryZoomItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!_items.Contains(item))
        {
            throw new ArgumentException("The item is not of this summary zoom.", nameof(item));
        }

        if (_items.Count == 1)
        {
            throw new InvalidOperationException("A summary zoom has at least one item.");
        }

        _ = _items.DetachItem(item);
        ArrangeItems();
    }

    /// <summary>
    /// Lays the items out by the grid rule when <see cref="Layout"/> is <see cref="SummaryZoomLayout.Grid"/> (spec 15 section 6.10, FR-MED-168); a fixed layout, and a frame without a size, keep their bounds.
    /// Adding and removing items does this; call it after the size of the frame changed.
    /// </summary>
    public void ArrangeItems()
    {
        if (_layout != SummaryZoomLayout.Grid || Transform?.Extent is not { } extent)
        {
            return;
        }

        Presentation? presentation = Presentation ?? (_items.Count > 0 ? _items[0].Target.HomePresentation : null);
        if (presentation is null)
        {
            return;
        }

        Rect2D[] places = SummaryZoomLayoutEngine.Arrange(extent, new Size2D(presentation.SlideSize.Width, presentation.SlideSize.Height), _items.Count);
        for (int i = 0; i < places.Length; i++)
        {
            _items[i].Bounds = places[i];
        }
    }

    // Moves an item to another position; a grid layout then lays the items out again.
    internal void MoveItem(SummaryZoomItem item, int index)
    {
        _ = _items.MoveItem(_items.IndexOf(item), index);
        ArrangeItems();
    }

    /// <summary>Finds the item of a section.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The item, or <see langword="null"/>.</returns>
    /// <remarks>Maps to <c>psuz:summaryZmObj</c> ([MS-PPTX]).</remarks>
    public SummaryZoomItem? Find(Section section)
    {
        ArgumentNullException.ThrowIfNull(section);
        return Items.FirstOrDefault(item => ReferenceEquals(item.Target, section));
    }

    /// <summary>Adds an item that was read, also a second one for a section.</summary>
    /// <param name="item">The item.</param>
    internal void AttachForRead(SummaryZoomItem item)
    {
        _items.AttachLastForRead(item);
    }

    Shape IDetachedCopy.CopyContent()
    {
        var copy = new SummaryZoomFrame { _layout = _layout };
        foreach (SummaryZoomItem item in _items)
        {
            copy._items.AttachLastForRead(item.Copy());
        }

        return copy;
    }

    private sealed class ItemList : ModelCollection<SummaryZoomItem>
    {
        public ItemList(ModelNode owner)
            : base(owner)
        {
        }
    }
}
