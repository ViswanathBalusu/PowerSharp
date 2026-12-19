// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <content>The factory of ink (spec 15 section 4.12, IR-MED-003).</content>
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Adds ink: a content part with an InkML part of its own that holds <paramref name="traces"/>, in front of every other shape of this collection
    /// (FR-MED-187, IR-MED-003). It is named <c>Ink</c> and a number.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Without <paramref name="bounds"/> the points are positions in the coordinate space of this collection (the slide, or the child space of a group), and
    /// the frame of the shape is the box of the points, as in PowerPoint: the strokes are drawn exactly there and reach half the width of the pen beyond
    /// the frame. With <paramref name="bounds"/> the points can be in any scale: they are fitted to the bounds, each axis on its own, and the pen keeps its
    /// size. Ink without extent on an axis, such as a straight horizontal stroke, is not stretched on it but runs through the middle of the bounds. Either
    /// way the traces of the new shape hold the points in its local coordinates (<see cref="InkPoint"/>). The frame is 360 EMU (1/1000 cm) larger than the
    /// distance between the outermost points, since PowerPoint counts both ends.
    /// </para>
    /// <para>
    /// Pressure is written on a scale of 0 to 32,767, the one PowerPoint uses, rounded to a whole number and cut at the ends; times are written in
    /// milliseconds when every point of a trace has one. Coordinates are written in 1/1000 cm (360 EMU).
    /// </para>
    /// <para>
    /// The InkML part does not exist before the presentation is saved; until then the relationship ID and the part name of
    /// <see cref="ContentPart.Target"/> are placeholders.
    /// </para>
    /// </remarks>
    /// <param name="traces">The strokes in drawing order; at least one. The ID of a trace is kept when it is a plain XML name.</param>
    /// <param name="bounds">The box for the points, with a positive width and height, or <see langword="null"/> to place the ink where its points are.</param>
    /// <returns>The new shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="traces"/> or an element of it is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="traces"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> has no area, or the frame is outside the coordinate range of a slide.</exception>
    public InkShape AddInk(IReadOnlyList<InkTrace> traces, Rect2D? bounds = null)
    {
        var ink = InkShape.CreateNew(traces, bounds);

        // The default name holds the ID (spec 09 section 6.16), so the ID is given before the shape is inserted; the insertion is then the one change.
        OwningTree?.AssignIds(ink);
        ink.Name = ink.HasId ? "Ink " + (ink.Id - 1).ToString(CultureInfo.InvariantCulture) : "Ink";
        Insert(Count, ink);
        return ink;
    }
}
