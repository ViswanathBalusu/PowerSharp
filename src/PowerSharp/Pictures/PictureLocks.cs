// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Pictures;

/// <summary>
/// The user-interface locks of a picture frame: the eleven attributes of <c>a:picLocks</c> (ECMA-376 Part 1 §20.1.2.2.31,
/// <c>CT_PictureLocking</c>; spec 14 section 3.3, FR-IMG-020, SR-IMG-004). A member that is <see langword="true"/> locks the
/// action; every member defaults to <see langword="false"/>, the schema default of its attribute.
/// </summary>
/// <remarks>
/// <para>
/// Locks are hints for user interfaces, as in PowerPoint: no member of the typed API consults them (FR-IMG-021). The agent
/// operations honour <see cref="NoCrop"/>, <see cref="NoChangeAspect"/>, <see cref="NoMove"/>, <see cref="NoResize"/> and
/// <see cref="NoRotation"/> unless the caller overrides them (spec 14 section 12.3).
/// </para>
/// <para>
/// The value is immutable; change one lock with <see langword="with"/>, for example
/// <c>frame.Locks = frame.Locks with { NoCrop = true }</c>. The same eleven locks are the <c>a:picLocks</c> subset of
/// <see cref="ShapeLockFlags"/> that <see cref="Shape.Locks"/> reports for the frame.
/// </para>
/// </remarks>
/// <param name="NoGrouping">The picture cannot be grouped (<c>noGrp</c>).</param>
/// <param name="NoSelect">The picture cannot be selected (<c>noSelect</c>).</param>
/// <param name="NoRotation">The picture cannot be rotated (<c>noRot</c>).</param>
/// <param name="NoChangeAspect">The aspect ratio cannot be changed when the picture is resized (<c>noChangeAspect</c>).</param>
/// <param name="NoMove">The picture cannot be moved (<c>noMove</c>).</param>
/// <param name="NoResize">The picture cannot be resized (<c>noResize</c>).</param>
/// <param name="NoEditPoints">The points of the geometry cannot be edited (<c>noEditPoints</c>).</param>
/// <param name="NoAdjustHandles">The adjust handles cannot be used (<c>noAdjustHandles</c>).</param>
/// <param name="NoChangeArrowheads">The arrowheads cannot be changed (<c>noChangeArrowheads</c>).</param>
/// <param name="NoChangeShapeType">The preset shape (the crop-to-shape mask) cannot be changed (<c>noChangeShapeType</c>).</param>
/// <param name="NoCrop">The picture cannot be cropped (<c>noCrop</c>).</param>
public readonly record struct PictureLocks(
    bool NoGrouping = false,
    bool NoSelect = false,
    bool NoRotation = false,
    bool NoChangeAspect = false,
    bool NoMove = false,
    bool NoResize = false,
    bool NoEditPoints = false,
    bool NoAdjustHandles = false,
    bool NoChangeArrowheads = false,
    bool NoChangeShapeType = false,
    bool NoCrop = false)
{
    /// <summary>Gets a value that tells whether any lock is set, so that a writer must emit <c>a:picLocks</c> (SR-IMG-004).</summary>
    public bool HasAny => this != default;

    /// <summary>Converts <see cref="ShapeLockFlags"/> to picture locks; flags outside the <c>a:picLocks</c> set are ignored.</summary>
    /// <param name="flags">The flags.</param>
    /// <returns>The picture locks.</returns>
    internal static PictureLocks FromFlags(ShapeLockFlags flags)
    {
        return new PictureLocks(
            NoGrouping: (flags & ShapeLockFlags.Grouping) != 0,
            NoSelect: (flags & ShapeLockFlags.Select) != 0,
            NoRotation: (flags & ShapeLockFlags.Rotate) != 0,
            NoChangeAspect: (flags & ShapeLockFlags.AspectRatio) != 0,
            NoMove: (flags & ShapeLockFlags.Move) != 0,
            NoResize: (flags & ShapeLockFlags.Resize) != 0,
            NoEditPoints: (flags & ShapeLockFlags.EditPoints) != 0,
            NoAdjustHandles: (flags & ShapeLockFlags.AdjustHandles) != 0,
            NoChangeArrowheads: (flags & ShapeLockFlags.ChangeArrowheads) != 0,
            NoChangeShapeType: (flags & ShapeLockFlags.ChangeShapeType) != 0,
            NoCrop: (flags & ShapeLockFlags.Crop) != 0);
    }

    /// <summary>Converts the picture locks to the <c>a:picLocks</c> subset of <see cref="ShapeLockFlags"/>.</summary>
    /// <returns>The flags.</returns>
    internal ShapeLockFlags ToFlags()
    {
        ShapeLockFlags flags = ShapeLockFlags.None;
        flags |= NoGrouping ? ShapeLockFlags.Grouping : ShapeLockFlags.None;
        flags |= NoSelect ? ShapeLockFlags.Select : ShapeLockFlags.None;
        flags |= NoRotation ? ShapeLockFlags.Rotate : ShapeLockFlags.None;
        flags |= NoChangeAspect ? ShapeLockFlags.AspectRatio : ShapeLockFlags.None;
        flags |= NoMove ? ShapeLockFlags.Move : ShapeLockFlags.None;
        flags |= NoResize ? ShapeLockFlags.Resize : ShapeLockFlags.None;
        flags |= NoEditPoints ? ShapeLockFlags.EditPoints : ShapeLockFlags.None;
        flags |= NoAdjustHandles ? ShapeLockFlags.AdjustHandles : ShapeLockFlags.None;
        flags |= NoChangeArrowheads ? ShapeLockFlags.ChangeArrowheads : ShapeLockFlags.None;
        flags |= NoChangeShapeType ? ShapeLockFlags.ChangeShapeType : ShapeLockFlags.None;
        flags |= NoCrop ? ShapeLockFlags.Crop : ShapeLockFlags.None;
        return flags;
    }
}
