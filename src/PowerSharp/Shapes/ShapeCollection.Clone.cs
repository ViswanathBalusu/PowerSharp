// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

// Cloning (spec 09 section 6.15, FR-SHP-253, T09.08.06).
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Inserts a deep copy of a shape, with everything inside it (spec 09 section 6.15, FR-SHP-253, FR-SHP-254): formatting, text, table content, links and the content that PowerSharp keeps
    /// without modelling it. The name stays; the clone and each shape inside it get a new ID and a new creation ID.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Connectors.</b> An end that is glued to a shape inside the clone's original is glued to the clone of that shape; an end that is glued to any other shape is free in the clone. The images are not
    /// copied: the original and the clone use the same ones. Comments and, without <see cref="ShapeCopyOptions.IncludeAnimations"/>, animations stay with the original.
    /// </para>
    /// <para>
    /// <b>Placeholders.</b> The clone of a placeholder is a placeholder too, except on a layout or a master, where shapes become placeholders only through the placeholder API (FR-SHP-257). A clone that
    /// does not inherit the frame of its original declares it.
    /// </para>
    /// <para>
    /// <b>Another presentation.</b> The original may belong to another presentation, which does not change and which the clone does not need any more. Its images, media, embedded objects, table styles and the
    /// parts of kept content come along. Theme colors, theme fonts and theme styles take the values of this presentation, and a placeholder binds to the layout of its new page. A link to a slide or custom
    /// show of the other presentation becomes <see cref="Hyperlink.None"/> and is reported as <c>PS0717</c>.
    /// </para>
    /// <para>The clone is one change of the presentation and one undo step.</para>
    /// </remarks>
    /// <typeparam name="T">The type of the shape.</typeparam>
    /// <param name="index">The z position of the clone, from 0 (backmost) to <see cref="ModelCollection{T}.Count"/> (frontmost).</param>
    /// <param name="source">The shape to clone: a shape of any page of this or another presentation, or one that was removed from it.</param>
    /// <param name="position">The offset of the clone in the coordinates of this collection, or <see langword="null"/> for the offset of the original.</param>
    /// <returns>The clone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of shapes, or <paramref name="position"/> is outside the coordinates of the format.</exception>
    /// <exception cref="InvalidOperationException">
    /// This collection belongs to a group that is in no tree; the original keeps content that refers to parts of its page, which cannot be carried to another page; or it is a zoom of another presentation.
    /// </exception>
#pragma warning disable RS0027 // The overload with the options needs its fourth argument, so that no call fits both.
    public T InsertClone<T>(int index, T source, Point2D? position = null)
#pragma warning restore RS0027
        where T : Shape
    {
        return InsertClone(index, source, position, new ShapeCopyOptions());
    }

    /// <summary>Inserts a deep copy of a shape as <see cref="InsertClone{T}(int, T, Point2D?)"/> does, with what the options add.</summary>
    /// <typeparam name="T">The type of the shape.</typeparam>
    /// <param name="index">The z position of the clone, from 0 (backmost) to <see cref="ModelCollection{T}.Count"/> (frontmost).</param>
    /// <param name="source">The shape to clone: a shape of any page of this or another presentation, or one that was removed from it.</param>
    /// <param name="position">The offset of the clone in the coordinates of this collection, or <see langword="null"/> for the offset of the original.</param>
    /// <param name="options">What the clone brings with it.</param>
    /// <returns>The clone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of shapes, or <paramref name="position"/> is outside the coordinates of the format.</exception>
    /// <exception cref="InvalidOperationException">The shape cannot be cloned here, for the reasons that the other overload names.</exception>
    public T InsertClone<T>(int index, T source, Point2D? position, ShapeCopyOptions options)
        where T : Shape
    {
        return InsertClone(index, source, position, options, null);
    }

    /// <summary>Inserts a deep copy with an importer that brings several shapes along and knows the counterparts of slides, which a zoom needs.</summary>
    internal T InsertClone<T>(int index, T source, Point2D? position, ShapeCopyOptions options, ShapeImporter? shared)
        where T : Shape
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        if (position is { } point)
        {
            _ = TransformValidation.CheckOffset(point, nameof(position));
        }

        if (OwningTree is not { } tree || FindPresentation() is not { } presentation)
        {
            throw new InvalidOperationException("Cannot insert a clone into " + ((ModelNode)Owner).DiagnosticName + ": it is in no shape tree. Add it to a page first.");
        }

        Presentation? home = source.Presentation ?? (source.IdTree?.Parent as SlideBase)?.HomePresentation;
        ShapeImporter? importer = shared is not null ? shared : home is null || ReferenceEquals(home, presentation) ? null : new ShapeImporter(home, presentation);
        if (importer is not null && shared is null)
        {
            ShapeImporter.ThrowIfNotImportable(source);
        }

        // The copy is made whole and detached, so that a refusal leaves the model as it was.
        ShapeFrame? frame = source.Placeholder is null ? null : source.GetEffectiveFrame().Value;
        ShapeCloner cloner = importer is null ? new ShapeCloner(presentation, source, tree) : new ShapeCloner(importer, source, tree);
        var clone = (T)cloner.Root;
        var stamp = PresentationVersion.Find(Owner);
        using var mutation = MutationScope.Begin(stamp);
        stamp?.BeginBatch();
        try
        {
            GiveIdentity(clone);
            cloner.ApplyIdentity();
            importer?.AddStyles();
            Insert(index, clone);
            cloner.CopyKeptState();
            if (importer is not null)
            {
                ShapeImporter.BindPlaceholders(clone);
            }

            if (frame is { } expected && clone.GetEffectiveFrame().Value != expected)
            {
                clone.DeclaredTransform = new DeclaredTransform(expected.Offset, expected.Extent, expected.Rotation, expected.FlipHorizontal, expected.FlipVertical);
            }

            if (position is { } offset)
            {
                ((Shape)clone).Transform = new DeclaredTransform(offset, null, null, null, null);
            }

            if (options.IncludeAnimations)
            {
                cloner.CopyAnimations();
            }
        }
        finally
        {
            stamp?.EndBatch(ChangeKind.Insert, Owner, clone, index, null);
        }

        return clone;
    }
}
