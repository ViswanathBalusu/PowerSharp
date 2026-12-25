// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

// The z-order commands (spec 09 section 6.12, S09.10, FR-SHP-220..224, IR-SHP-010). Every command is a set of moves inside this collection
// (ModelCollection<T>.MoveItem), so a shape keeps its parent, its ID and everything that is keyed by it (animation targets, connector ends,
// comments, hyperlinks); the trackers that follow what enters and leaves a collection see no removal and no insertion, and the anchors of
// preserved content follow the children they name. A command is one change of the presentation however many shapes it moves.
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Moves <paramref name="shape"/> to the end of this collection, in front of every other shape of it (FR-SHP-220). A shape that is
    /// frontmost already stays.
    /// </summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not in this collection.</exception>
    public void BringToFront(Shape shape)
    {
        Arrange([shape], nameof(shape), ZDirection.Front, ZOrderStep.OnePosition);
    }

    /// <summary>
    /// Moves <paramref name="shapes"/> to the end of this collection, in front of every other shape of it, keeping their order among each
    /// other (FR-SHP-220, FR-SHP-223). It is one change of the presentation.
    /// </summary>
    /// <param name="shapes">Distinct shapes of this collection, in any order; an empty list changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A shape is not in this collection or is listed twice.</exception>
    public void BringToFront(IReadOnlyList<Shape> shapes)
    {
        Arrange(shapes, nameof(shapes), ZDirection.Front, ZOrderStep.OnePosition);
    }

    /// <summary>
    /// Moves <paramref name="shape"/> to the start of this collection, behind every other shape of it (FR-SHP-220). A shape that is
    /// backmost already stays.
    /// </summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not in this collection.</exception>
    public void SendToBack(Shape shape)
    {
        Arrange([shape], nameof(shape), ZDirection.Back, ZOrderStep.OnePosition);
    }

    /// <summary>
    /// Moves <paramref name="shapes"/> to the start of this collection, behind every other shape of it, keeping their order among each
    /// other (FR-SHP-220, FR-SHP-223). It is one change of the presentation.
    /// </summary>
    /// <param name="shapes">Distinct shapes of this collection, in any order; an empty list changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A shape is not in this collection or is listed twice.</exception>
    public void SendToBack(IReadOnlyList<Shape> shapes)
    {
        Arrange(shapes, nameof(shapes), ZDirection.Back, ZOrderStep.OnePosition);
    }

    /// <summary>
    /// Moves <paramref name="shape"/> one step toward the front: past the nearest shape in front of it whose rotated bounds on the slide
    /// overlap its own, or by one position when none does (<see cref="ZOrderStep.NextOverlapping"/>), or by exactly one position
    /// (<see cref="ZOrderStep.OnePosition"/>) (FR-SHP-221, FR-SHP-222). A shape that is frontmost already stays.
    /// </summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <param name="step">How far to move.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not in this collection.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not a member of <see cref="ZOrderStep"/>.</exception>
    /// <remarks>
    /// Rectangles overlap when they share area; rectangles that only touch at an edge do not. A shape without width or height, such as a
    /// horizontal line, overlaps what it touches or crosses along that axis.
    /// </remarks>
    public void BringForward(Shape shape, ZOrderStep step)
    {
        Arrange([shape], nameof(shape), ZDirection.Forward, step);
    }

    /// <summary>Moves <paramref name="shape"/> one step toward the front, past the nearest overlapping shape in front of it (<see cref="ZOrderStep.NextOverlapping"/>).</summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not in this collection.</exception>
    /// <remarks>See <see cref="BringForward(Shape, ZOrderStep)"/>.</remarks>
    public void BringForward(Shape shape)
    {
        Arrange([shape], nameof(shape), ZDirection.Forward, ZOrderStep.NextOverlapping);
    }

    /// <summary>Moves <paramref name="shapes"/> one step toward the front, as <see cref="BringForward(Shape, ZOrderStep)"/> with <see cref="ZOrderStep.NextOverlapping"/> does for one shape.</summary>
    /// <param name="shapes">Distinct shapes of this collection, in any order; an empty list changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A shape is not in this collection or is listed twice.</exception>
    /// <remarks>See <see cref="BringForward(IReadOnlyList{Shape}, ZOrderStep)"/>.</remarks>
    public void BringForward(IReadOnlyList<Shape> shapes)
    {
        Arrange(shapes, nameof(shapes), ZDirection.Forward, ZOrderStep.NextOverlapping);
    }

    /// <summary>
    /// Moves <paramref name="shapes"/> one step toward the front (FR-SHP-223, spec 09 section 6.12): the frontmost shape first, each past the
    /// nearest shape of the others in front of it that its step selects, and none past a selected shape that is in front of it, so that the
    /// shapes keep their order among each other. Only the shapes that are not listed count as shapes to pass. It is one change of the presentation.
    /// </summary>
    /// <param name="shapes">Distinct shapes of this collection, in any order; an empty list changes nothing.</param>
    /// <param name="step">How far to move each shape.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A shape is not in this collection or is listed twice.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not a member of <see cref="ZOrderStep"/>.</exception>
    public void BringForward(IReadOnlyList<Shape> shapes, ZOrderStep step)
    {
        Arrange(shapes, nameof(shapes), ZDirection.Forward, step);
    }

    /// <summary>
    /// Moves <paramref name="shape"/> one step toward the back: behind the nearest shape behind it whose rotated bounds on the slide overlap its
    /// own, or by one position when none does (<see cref="ZOrderStep.NextOverlapping"/>), or by exactly one position
    /// (<see cref="ZOrderStep.OnePosition"/>) (FR-SHP-221, FR-SHP-222). A shape that is backmost already stays.
    /// </summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <param name="step">How far to move.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not in this collection.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not a member of <see cref="ZOrderStep"/>.</exception>
    /// <remarks>Overlap is as for <see cref="BringForward(Shape, ZOrderStep)"/>.</remarks>
    public void SendBackward(Shape shape, ZOrderStep step)
    {
        Arrange([shape], nameof(shape), ZDirection.Backward, step);
    }

    /// <summary>Moves <paramref name="shape"/> one step toward the back, behind the nearest overlapping shape behind it (<see cref="ZOrderStep.NextOverlapping"/>).</summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not in this collection.</exception>
    /// <remarks>See <see cref="SendBackward(Shape, ZOrderStep)"/>.</remarks>
    public void SendBackward(Shape shape)
    {
        Arrange([shape], nameof(shape), ZDirection.Backward, ZOrderStep.NextOverlapping);
    }

    /// <summary>Moves <paramref name="shapes"/> one step toward the back, as <see cref="SendBackward(Shape, ZOrderStep)"/> with <see cref="ZOrderStep.NextOverlapping"/> does for one shape.</summary>
    /// <param name="shapes">Distinct shapes of this collection, in any order; an empty list changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A shape is not in this collection or is listed twice.</exception>
    /// <remarks>See <see cref="SendBackward(IReadOnlyList{Shape}, ZOrderStep)"/>.</remarks>
    public void SendBackward(IReadOnlyList<Shape> shapes)
    {
        Arrange(shapes, nameof(shapes), ZDirection.Backward, ZOrderStep.NextOverlapping);
    }

    /// <summary>
    /// Moves <paramref name="shapes"/> one step toward the back (FR-SHP-223, spec 09 section 6.12): the backmost shape first, each behind the
    /// nearest shape of the others behind it that its step selects, and none behind a selected shape that is behind it, so that the shapes
    /// keep their order among each other. Only the shapes that are not listed count as shapes to pass. It is one change of the presentation.
    /// </summary>
    /// <param name="shapes">Distinct shapes of this collection, in any order; an empty list changes nothing.</param>
    /// <param name="step">How far to move each shape.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A shape is not in this collection or is listed twice.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not a member of <see cref="ZOrderStep"/>.</exception>
    public void SendBackward(IReadOnlyList<Shape> shapes, ZOrderStep step)
    {
        Arrange(shapes, nameof(shapes), ZDirection.Backward, step);
    }

    private enum ZDirection
    {
        Front,
        Back,
        Forward,
        Backward,
    }

    // The model: the listed shapes are lifted out; the others keep their order (the list "others"); each lifted shape j sits in a slot, the
    // number of others behind it. A command gives every lifted shape a new slot; shapes in the same slot keep the order they had, and a slot never
    // passes that of a lifted shape on its far side, so the order among the lifted shapes cannot change (FR-SHP-223). With one shape this is
    // the algorithm of section 6.12: the shape ends directly in front of (behind) the first overlapping shape in that direction.
    private void Arrange(IReadOnlyList<Shape> shapes, string parameterName, ZDirection direction, ZOrderStep step)
    {
        ArgumentNullException.ThrowIfNull(shapes, parameterName);
        ModelProperty.ThrowIfUndefined(step, nameof(step));
        int[] positions = FindPositions(shapes, parameterName);
        int lifted = positions.Length;
        if (lifted == 0)
        {
            return;
        }

        int[] slots = new int[lifted];
        for (int j = 0; j < lifted; j++)
        {
            slots[j] = positions[j] - j;
        }

        int others = Count - lifted;
        int[] targets = direction switch
        {
            ZDirection.Front => Filled(lifted, others),
            ZDirection.Back => Filled(lifted, 0),
            ZDirection.Forward => StepSlots(positions, slots, others, forward: true, step),
            _ => StepSlots(positions, slots, others, forward: false, step),
        };

        // Moving to the front, the frontmost shape goes first and every move passes shapes that are not lifted or already placed; toward the
        // back the backmost goes first. A shape that has not been moved yet is still at its first position.
        bool towardFront = direction is ZDirection.Front or ZDirection.Forward;
        var moves = new List<(int From, int To)>(lifted);
        for (int k = 0; k < lifted; k++)
        {
            int j = towardFront ? lifted - 1 - k : k;
            int to = targets[j] + j;
            if (to != positions[j])
            {
                moves.Add((positions[j], to));
            }
        }

        if (moves.Count == 0)
        {
            return;
        }

        if (moves.Count == 1)
        {
            _ = MoveItem(moves[0].From, moves[0].To);
            return;
        }

        using var batch = ChangeBatch.Begin((ModelNode)Owner);
        foreach ((int from, int to) in moves)
        {
            _ = MoveItem(from, to);
        }
    }

    private static int[] Filled(int length, int value)
    {
        int[] result = new int[length];
        Array.Fill(result, value);
        return result;
    }

    // The new slot of each lifted shape for one step toward the front or the back.
    private int[] StepSlots(int[] positions, int[] slots, int others, bool forward, ZOrderStep step)
    {
        int lifted = positions.Length;
        int[] targets = new int[lifted];
        Shape[]? rest = null;
        for (int k = 0; k < lifted; k++)
        {
            int j = forward ? lifted - 1 - k : k;
            int slot = slots[j];
            int target = forward ? Math.Min(slot + 1, others) : Math.Max(slot - 1, 0);
            if (step == ZOrderStep.NextOverlapping)
            {
                rest ??= OtherShapes(positions, others);
                Rect2D own = this[positions[j]].GetSlideBounds();
                if (forward)
                {
                    for (int t = slot; t < others; t++)
                    {
                        if (Overlaps(own, rest[t].GetSlideBounds()))
                        {
                            target = t + 1;
                            break;
                        }
                    }
                }
                else
                {
                    for (int t = slot - 1; t >= 0; t--)
                    {
                        if (Overlaps(own, rest[t].GetSlideBounds()))
                        {
                            target = t;
                            break;
                        }
                    }
                }
            }

            // Not past a lifted shape that is on the far side, which has moved already.
            if (k > 0)
            {
                int neighbour = targets[forward ? j + 1 : j - 1];
                target = forward ? Math.Min(target, neighbour) : Math.Max(target, neighbour);
            }

            targets[j] = target;
        }

        return targets;
    }

    // The shapes that are not lifted, in order.
    private Shape[] OtherShapes(int[] positions, int others)
    {
        var rest = new Shape[others];
        int next = 0;
        int lift = 0;
        for (int i = 0; i < Count; i++)
        {
            if (lift < positions.Length && positions[lift] == i)
            {
                lift++;
            }
            else
            {
                rest[next++] = this[i];
            }
        }

        return rest;
    }

    // The positions of the shapes in this collection, in ascending order.
    private int[] FindPositions(IReadOnlyList<Shape> shapes, string parameterName)
    {
        var requested = new HashSet<Shape>(shapes.Count, ReferenceEqualityComparer.Instance);
        for (int i = 0; i < shapes.Count; i++)
        {
            Shape shape = shapes[i] ?? throw new ArgumentNullException(parameterName, "The list holds a null shape at position " + i + ".");
            if (!requested.Add(shape))
            {
                throw new ArgumentException("The list holds the same shape twice (position " + i + ").", parameterName);
            }
        }

        int[] positions = new int[requested.Count];
        int found = 0;
        for (int i = 0; i < Count && found < positions.Length; i++)
        {
            if (requested.Contains(this[i]))
            {
                positions[found++] = i;
            }
        }

        if (found != positions.Length)
        {
            throw new ArgumentException("A shape is not in this collection of " + (Owner as ModelNode)?.DiagnosticName + ".", parameterName);
        }

        return positions;
    }

    // Whether two measured rectangles overlap: they share area, or, along an axis on which one of them has no extent, they touch or cross.
    internal static bool Overlaps(Rect2D a, Rect2D b)
    {
        return OverlapsOnAxis(a.Left.Emu, a.Right.Emu, b.Left.Emu, b.Right.Emu)
            && OverlapsOnAxis(a.Top.Emu, a.Bottom.Emu, b.Top.Emu, b.Bottom.Emu);
    }

    private static bool OverlapsOnAxis(long start, long end, long otherStart, long otherEnd)
    {
        return start == end || otherStart == otherEnd
            ? start <= otherEnd && otherStart <= end
            : start < otherEnd && otherStart < end;
    }
}
