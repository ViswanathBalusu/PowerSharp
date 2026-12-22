// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>How a summary zoom places its items.</summary>
public enum SummaryZoomLayout
{
    /// <summary>The items are laid out in a grid.</summary>
    Grid = 0,

    /// <summary>The items stay where they are.</summary>
    Fixed = 1,
}

/// <summary>A zoom with one item per section (<c>…/powerpoint/2016/summaryzoom</c>, FR-MED-162).</summary>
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
    public override ShapeKind Kind => ShapeKind.SummaryZoom;

    /// <summary>Gets or sets the layout.</summary>
    public SummaryZoomLayout Layout
    {
        get => _layout;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            ModelProperty.Set(this, ref _layout, value);
        }
    }

    /// <summary>Gets the items in order.</summary>
    public IReadOnlyList<SummaryZoomItem> Items => _items;

    /// <summary>Adds an item for a section at the end. Its bounds are empty until they are set.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException">The section is of another presentation or has an item already.</exception>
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

        var item = new SummaryZoomItem(section);
        _items.AttachLast(item);
        return item;
    }

    /// <summary>Removes an item.</summary>
    /// <param name="item">The item.</param>
    /// <exception cref="ArgumentException">The item is not of this zoom.</exception>
    /// <exception cref="InvalidOperationException">It is the last item: a summary zoom has at least one.</exception>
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
    }

    /// <summary>Finds the item of a section.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The item, or <see langword="null"/>.</returns>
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
