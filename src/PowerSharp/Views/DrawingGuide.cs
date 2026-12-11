// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp;

/// <summary>
/// A drawing guide: a line that the editor shows over a page and that shapes snap to (<c>p15:guide</c> of the guide lists of
/// masters, layouts, the notes and handout masters and the presentation, and <c>p:guide</c> of the view properties; ECMA-376
/// part 1 section 19.2.2 and [MS-PPTX] 2.4.3.3; spec 07 section 4.13, FR-DOM-245, FR-DOM-246, SR-DOM-028). The guide
/// collection of the page or view that holds it is <see cref="DrawingGuideCollection"/>.
/// </summary>
/// <remarks>
/// <para>
/// A guide has an <see cref="Orientation"/> and a <see cref="Position"/>, the distance from the left edge of the slide for a
/// vertical guide and from the top edge for a horizontal one. The color, the ID and the name are declared values that are
/// <see langword="null"/> when the file declares none (AP3); <see cref="UserDrawn"/> defaults to <see langword="false"/>, the
/// schema default.
/// </para>
/// <para>
/// A guide that is part of a collection keeps its position within the slide: <see cref="Orientation"/> and
/// <see cref="Position"/> refuse a value outside 0 and the slide width (vertical) or the slide height (horizontal), as
/// <see cref="DrawingGuideCollection.Add"/> does (FR-DOM-246). A guide read from a file keeps its position as read, even
/// when it lies outside the slide. A guide that is in no collection has no slide to check against and accepts any position
/// that is not negative.
/// </para>
/// </remarks>
public sealed class DrawingGuide : ModelNode
{
    private DrawingGuideOrientation _orientation;
    private Length _position;
    private Rgb24? _color;
    private uint? _id;
    private string? _name;
    private bool _userDrawn;

    // The collection that holds the guide, which knows the slide size; set while the guide is in it.
    private DrawingGuideCollection? _collection;

    /// <summary>Initializes a detached guide. <see cref="DrawingGuideCollection"/> creates them.</summary>
    /// <param name="orientation">The orientation; the collection has checked it.</param>
    /// <param name="position">The position; the collection has checked it, or keeps it as read.</param>
    /// <param name="color">The color, or <see langword="null"/>.</param>
    /// <param name="id">The ID, or <see langword="null"/>.</param>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <param name="userDrawn">Whether the user drew the guide.</param>
    internal DrawingGuide(DrawingGuideOrientation orientation, Length position, Rgb24? color, uint? id, string? name, bool userDrawn)
    {
        _orientation = orientation;
        _position = position;
        _color = color;
        _id = id;
        _name = name;
        _userDrawn = userDrawn;
    }

    /// <summary>
    /// Gets or sets the orientation (<c>orient</c>); the schema default is <see cref="DrawingGuideOrientation.Vertical"/>.
    /// Changing it re-checks <see cref="Position"/> against the other side of the slide.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is not a member of <see cref="DrawingGuideOrientation"/>, or the guide is in a collection and its position lies
    /// outside the slide in the new orientation. Nothing changes.
    /// </exception>
    public DrawingGuideOrientation Orientation
    {
        get => _orientation;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            if (value != _orientation)
            {
                DrawingGuideCollection.ThrowIfOutsideSlide(_collection, value, _position, nameof(value));
            }

            ModelProperty.Set(this, ref _orientation, value);
        }
    }

    /// <summary>
    /// Gets or sets the position (<c>pos</c>): the distance from the left edge of the slide for a vertical guide and from the
    /// top edge for a horizontal one. The file stores it in master units of 1/576 inch; the model holds a length (spec 07 section 3.3).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is negative, or the guide is in a collection and the value is more than the slide width (vertical) or height
    /// (horizontal). Nothing changes.
    /// </exception>
    public Length Position
    {
        get => _position;
        set
        {
            if (value != _position)
            {
                DrawingGuideCollection.ThrowIfOutsideSlide(_collection, _orientation, value, nameof(value));
            }

            ModelProperty.Set(this, ref _position, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared color of the line (<c>p15:clr</c>) as an sRGB value, or <see langword="null"/> when the file
    /// declares none and the editor draws the line in its default color.
    /// </summary>
    public Rgb24? Color
    {
        get => _color;
        set => ModelProperty.Set(this, ref _color, value);
    }

    /// <summary>
    /// Gets or sets the declared ID of the guide (<c>p15:guide@id</c>), or <see langword="null"/> when the file declares none,
    /// which is the case for the guides of the view properties. IDs are not checked for uniqueness.
    /// </summary>
    public uint? Id
    {
        get => _id;
        set => ModelProperty.Set(this, ref _id, value);
    }

    /// <summary>Gets or sets the declared name of the guide (<c>name</c>), or <see langword="null"/> when the file declares none.</summary>
    public string? Name
    {
        get => _name;
        set => ModelProperty.Set(this, ref _name, value);
    }

    /// <summary>Gets or sets a value indicating whether the user drew the guide (<c>userDrawn</c>); the default is <see langword="false"/>.</summary>
    public bool UserDrawn
    {
        get => _userDrawn;
        set => ModelProperty.Set(this, ref _userDrawn, value);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "DrawingGuide";

    /// <summary>Records the collection that holds the guide, or <see langword="null"/> when the guide left it.</summary>
    /// <param name="collection">The collection.</param>
    internal void SetCollection(DrawingGuideCollection? collection)
    {
        _collection = collection;
    }
}
