// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp;

/// <summary>
/// The drawing guides of a slide master, a layout, the notes master or the handout master (<c>p15:sldGuideLst</c> of the
/// page's extension list), or of the slide or notes view of the presentation (<see cref="CommonSlideViewProperties.Guides"/>:
/// <c>p15:sldGuideLst</c> and <c>p15:notesGuideLst</c> of the presentation's extension list and <c>p:guideLst</c> of the view
/// properties); spec 07 section 4.13, FR-DOM-245, FR-DOM-246, SR-DOM-013, SR-DOM-027, SR-DOM-095. The page or the view properties
/// own the collection for their whole life; a guide's <see cref="ModelNode.Parent"/> is that owner.
/// </summary>
/// <remarks>
/// <para>
/// Guides added through <see cref="Add"/> lie within the slide: 0 to the slide width for a vertical guide and 0 to the slide height
/// for a horizontal one, both limits included (FR-DOM-246). The slide size is that of the presentation the owner belongs to;
/// the notes master and the handout master are checked against it too, as the requirement states. An owner that belongs to no
/// presentation yet, such as view properties that are not assigned, has no slide size, and then the only check is that the
/// position is not negative.
/// </para>
/// <para>
/// Guides read from a file keep their values, including positions outside the slide, and a change of the slide size does not
/// move or drop guides; the format readers use an internal path that does not check.
/// </para>
/// </remarks>
public sealed class DrawingGuideCollection : ModelCollection<DrawingGuide>
{
    private readonly ModelNode _ownerNode;

    /// <summary>Initializes the empty guide collection of <paramref name="owner"/>.</summary>
    /// <param name="owner">The page or the view properties that hold the collection.</param>
    internal DrawingGuideCollection(ModelNode owner)
        : base(owner)
    {
        _ownerNode = owner;
    }

    /// <summary>
    /// Creates a guide and appends it (FR-DOM-245, FR-DOM-246). The color, the ID and the name are undeclared and the guide is
    /// not marked as drawn by the user; set them on the returned guide.
    /// </summary>
    /// <param name="orientation">The orientation.</param>
    /// <param name="position">The position: 0 to the slide width for a vertical guide, 0 to the slide height for a horizontal one.</param>
    /// <returns>The new guide.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="orientation"/> is not a member of <see cref="DrawingGuideOrientation"/>, or <paramref name="position"/>
    /// lies outside the slide. Nothing changes.
    /// </exception>
    public DrawingGuide Add(DrawingGuideOrientation orientation, Length position)
    {
        ModelProperty.ThrowIfUndefined(orientation, nameof(orientation));
        ThrowIfOutsideSlide(this, orientation, position, nameof(position));
        var guide = new DrawingGuide(orientation, position, null, null, null, false);
        AttachLast(guide);
        return guide;
    }

    /// <summary>Removes <paramref name="guide"/>.</summary>
    /// <param name="guide">The guide to remove.</param>
    /// <returns><see langword="true"/> when the guide was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="guide"/> is <see langword="null"/>.</exception>
    public bool Remove(DrawingGuide guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        return DetachItem(guide);
    }

    /// <summary>Removes the guide at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="ModelCollection{T}.Count"/>.</exception>
    public void RemoveAt(int index)
    {
        DetachAt(index);
    }

    /// <summary>Removes every guide. Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        DetachAll();
    }

    /// <summary>
    /// Appends a guide read from a file with the values it carries and without checking the position against the slide
    /// (FR-DOM-246: values read from files are kept). The format readers call it.
    /// </summary>
    /// <param name="orientation">The orientation.</param>
    /// <param name="position">The position as read.</param>
    /// <param name="color">The declared color, or <see langword="null"/>.</param>
    /// <param name="id">The declared ID, or <see langword="null"/>.</param>
    /// <param name="name">The declared name, or <see langword="null"/>.</param>
    /// <param name="userDrawn">The <c>userDrawn</c> flag.</param>
    /// <returns>The new guide.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="orientation"/> is not a member of <see cref="DrawingGuideOrientation"/>.</exception>
    internal DrawingGuide AddLoaded(DrawingGuideOrientation orientation, Length position, Rgb24? color, uint? id, string? name, bool userDrawn)
    {
        ModelProperty.ThrowIfUndefined(orientation, nameof(orientation));
        var guide = new DrawingGuide(orientation, position, color, id, name, userDrawn);
        AttachLast(guide);
        return guide;
    }

    /// <summary>
    /// Checks that a guide of <paramref name="orientation"/> may lie at <paramref name="position"/> in the slide of the
    /// presentation that <paramref name="collection"/> belongs to: 0 to the slide width (vertical) or height (horizontal),
    /// both limits included. Without a collection, or when its owner belongs to no presentation, only a negative position is refused.
    /// </summary>
    /// <param name="collection">The collection of the guide, or <see langword="null"/> for a guide that is in none.</param>
    /// <param name="orientation">The orientation.</param>
    /// <param name="position">The position.</param>
    /// <param name="paramName">The parameter that holds the position or the orientation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the slide.</exception>
    internal static void ThrowIfOutsideSlide(DrawingGuideCollection? collection, DrawingGuideOrientation orientation, Length position, string paramName)
    {
        if (position.Emu < 0)
        {
            throw new ArgumentOutOfRangeException(
                paramName, position, "A guide position cannot be negative; it is the distance from the left or top edge of the slide.");
        }

        if (collection?.GetSlideSize() is not { } size)
        {
            return;
        }

        bool vertical = orientation == DrawingGuideOrientation.Vertical;
        Length limit = vertical ? size.Width : size.Height;
        if (position.Emu > limit.Emu)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                position,
                "A " + (vertical ? "vertical" : "horizontal") + " guide must lie within 0 and the slide " + (vertical ? "width" : "height")
                + " (" + limit.Emu.ToString(CultureInfo.InvariantCulture) + " EMU), but the position is "
                + position.Emu.ToString(CultureInfo.InvariantCulture) + " EMU (FR-DOM-246).");
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttached(DrawingGuide item)
    {
        item.SetCollection(this);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(DrawingGuide item)
    {
        item.SetCollection(null);
    }

    // The size of the slides of the presentation that the owner belongs to, or null while the owner belongs to none.
    private SlideSize? GetSlideSize()
    {
        Presentation? presentation = _ownerNode is SlideBase page ? page.HomePresentation : _ownerNode.Presentation;
        return presentation?.SlideSize;
    }
}
