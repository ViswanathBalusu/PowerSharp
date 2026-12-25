// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// What the read of one part knows about the transforms of its shapes beside the model. The transform itself is on the shape (<see cref="Shape.DeclaredTransform"/>,
/// <see cref="GroupShape.DeclaredGroupTransform"/>) and nowhere else: the readers of <c>a:xfrm</c>, <c>p:xfrm</c> and the group transform store it there through this table, and the
/// writer takes it from there (T09.02.07, T09.06.01). The table keeps the transform as it was read and the payloads that its element kept, so that an unchanged transform is written as
/// read and a changed one adds only what the model needs (SR-SHP-045, SR-SHP-080). Not thread-safe: one table belongs to one read or write of a part.
/// </summary>
[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "The transform is on the shape; the members stay on the table, which is what the readers and writers of a part are given.")]
internal sealed class ShapeTransformTable
{
    private readonly Dictionary<Shape, ReadRecord> _reads = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the number of shapes whose transform was read.</summary>
    public int Count => _reads.Count;

    /// <summary>Stores the transform that was read on the shape and records it as read.</summary>
    /// <param name="shape">The shape, which is not a group.</param>
    /// <param name="read">What the reader returned.</param>
    public void SetRead(Shape shape, TransformRead read)
    {
        ArgumentNullException.ThrowIfNull(shape);
        shape.DeclaredTransform = read.Transform;
        _reads[shape] = new ReadRecord(read.Transform, null, read.Preserved.IsDefault ? [] : read.Preserved);
    }

    /// <summary>Stores the transform that was read on the group and records it as read.</summary>
    /// <param name="group">The group.</param>
    /// <param name="read">What the reader returned.</param>
    public void SetRead(GroupShape group, GroupTransformRead read)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.DeclaredGroupTransform = read.Transform;
        _reads[group] = new ReadRecord(null, read.Transform, read.Preserved.IsDefault ? [] : read.Preserved);
    }

    /// <summary>Sets the transform of a shape, keeping what the read recorded for it.</summary>
    /// <param name="shape">The shape; for a group, use <see cref="SetGroup"/>.</param>
    /// <param name="transform">The transform, or <see langword="null"/> to write none.</param>
    public void Set(Shape shape, DeclaredTransform? transform)
    {
        ArgumentNullException.ThrowIfNull(shape);
        shape.DeclaredTransform = transform;
    }

    /// <summary>Sets the transform of a group, keeping what the read recorded for it.</summary>
    /// <param name="group">The group.</param>
    /// <param name="transform">The transform, or <see langword="null"/> to write none.</param>
    public void SetGroup(GroupShape group, DeclaredGroupTransform? transform)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.DeclaredGroupTransform = transform;
    }

    /// <summary>Gets the transform of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The transform, or <see langword="null"/> when the shape has none.</returns>
    public DeclaredTransform? Get(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.DeclaredTransform;
    }

    /// <summary>Gets the transform of a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The transform, or <see langword="null"/> when the group has none.</returns>
    public DeclaredGroupTransform? GetGroup(GroupShape group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group.DeclaredGroupTransform;
    }

    /// <summary>Gets the transform of a shape together with what the read recorded for it.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="entry">The entry, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the shape has a transform or had one when it was read.</returns>
    public bool TryGetEntry(Shape shape, [NotNullWhen(true)] out Entry? entry)
    {
        ArgumentNullException.ThrowIfNull(shape);
        DeclaredTransform? transform = shape.DeclaredTransform;
        DeclaredGroupTransform? groupTransform = (shape as GroupShape)?.DeclaredGroupTransform;
        if (!_reads.TryGetValue(shape, out ReadRecord? read) && transform is null && groupTransform is null)
        {
            entry = null;
            return false;
        }

        entry = new Entry(transform, groupTransform, read?.Transform, read?.GroupTransform, read?.Preserved ?? []);
        return true;
    }

    /// <summary>
    /// Moves the transform of a shape, and what the read recorded for it, to another shape of the same class of transform, as
    /// <see cref="NonVisualPropertiesReader.TransferPreservation"/> does when a staging shape is replaced.
    /// </summary>
    /// <param name="from">The shape that has the transform.</param>
    /// <param name="to">The shape that takes it over; nothing changes when <paramref name="from"/> has none.</param>
    public void Transfer(Shape from, Shape to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (ReferenceEquals(from, to))
        {
            return;
        }

        if (from is GroupShape fromGroup && to is GroupShape toGroup)
        {
            toGroup.DeclaredGroupTransform = fromGroup.DeclaredGroupTransform ?? toGroup.DeclaredGroupTransform;
            fromGroup.DeclaredGroupTransform = null;
        }
        else
        {
            to.DeclaredTransform = from.DeclaredTransform ?? to.DeclaredTransform;
            from.DeclaredTransform = null;
        }

        if (_reads.Remove(from, out ReadRecord? read))
        {
            _reads[to] = read;
        }
    }

    /// <summary>Copies what the read recorded for a shape to another shape, in this table or in another one; the shapes hold the same payloads.</summary>
    /// <param name="from">The shape that was read.</param>
    /// <param name="to">The shape that gets the record; nothing changes when <paramref name="from"/> has none.</param>
    /// <param name="target">The table that gets the record.</param>
    internal void CopyRead(Shape from, Shape to, ShapeTransformTable target)
    {
        if (_reads.TryGetValue(from, out ReadRecord? read))
        {
            target._reads[to] = read;
        }
    }
    /// <summary>Creates the reader of the <c>p:xfrm</c> of graphic frames that records into this table (<see cref="TransformReader.CreateGraphicFrameReader"/>).</summary>
    /// <returns>The reader, for <see cref="ShapeTreeSeams.RegisterChild"/>.</returns>
    public ShapeChildReader CreateGraphicFrameReader()
    {
        return TransformReader.CreateGraphicFrameReader(SetRead);
    }

    /// <summary>The transform of one shape with what the read of its element recorded.</summary>
    /// <param name="Transform">The transform of a shape that is not a group, or <see langword="null"/>.</param>
    /// <param name="GroupTransform">The transform of a group, or <see langword="null"/>.</param>
    /// <param name="ReadTransform">The transform of a shape as it was read, or <see langword="null"/> when none was read.</param>
    /// <param name="ReadGroupTransform">The transform of a group as it was read, or <see langword="null"/> when none was read.</param>
    /// <param name="Preserved">The payloads that the element of the transform kept; the shape holds them.</param>
    internal sealed record Entry(
        DeclaredTransform? Transform,
        DeclaredGroupTransform? GroupTransform,
        DeclaredTransform? ReadTransform,
        DeclaredGroupTransform? ReadGroupTransform,
        ImmutableArray<PreservedPayload> Preserved);

    // The transform as it was read, one of the two, and the payloads that its element kept.
    private sealed record ReadRecord(DeclaredTransform? Transform, DeclaredGroupTransform? GroupTransform, ImmutableArray<PreservedPayload> Preserved);
}

/// <summary>
/// Writes the transform of a shape (<c>a:xfrm</c> in <c>p:spPr</c>, <c>p:xfrm</c> of a frame) or of a group (<c>a:xfrm</c> in <c>p:grpSpPr</c>), the counterpart of
/// <see cref="TransformReader"/> (spec 09 sections 4.2 and 5.3).
/// </summary>
/// <remarks>
/// <para>
/// <b>Offset and extent.</b> A transform that is as it was read is written as read, with only the components the file had. A transform that changed writes both <c>a:off</c>
/// and <c>a:ext</c> (SR-SHP-045); a component the transform does not declare comes from the effective frame of the shape
/// (<see cref="ShapeTreeWriteSeams.EffectiveFrames"/>), or is 0 for a shape that is not a placeholder; a placeholder without an effective frame leaves it out, because it
/// inherits it. A group writes <c>a:chOff</c> and <c>a:chExt</c> too; a child space that it does not declare is written as the one it has without the elements, which is how the
/// children are placed (<see cref="CompleteChildSpace"/>).
/// </para>
/// <para>
/// <b>Rotation and flips.</b> <c>rot</c>, <c>flipH</c> and <c>flipV</c> are written when the transform declares them and they were in the file, or when they hold a value other
/// than their default and the kind renders them (<see cref="RotationSupport.Supports"/>); a table, chart, SmartArt or unknown frame never gets one it did not have
/// (SR-SHP-080). A placeholder also writes a declared default when the placeholder it inherits from has another value, which would otherwise apply again when the file is read
/// (FR-SHP-058).
/// </para>
/// <para>Attributes and children that the reader kept go back in their places (FR-SHP-028).</para>
/// </remarks>
internal static class TransformWriter
{
    private static readonly PptxAttributeOrder s_order = new("rot", "flipH", "flipV");
    private static readonly PptxAttributeOrder s_pointOrder = new("x", "y");
    private static readonly PptxAttributeOrder s_sizeOrder = new("cx", "cy");

    /// <summary>Writes the transform of a shape that is not a group.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="prefix">The prefix of the element: <c>a</c> in <c>p:spPr</c>, <c>p</c> for a frame.</param>
    /// <param name="localName">The local name of the element, <c>xfrm</c>.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="transform">The transform.</param>
    public static void Write(ShapeWriteServices services, string prefix, string localName, Shape shape, DeclaredTransform transform)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(transform);
        ShapeTransformTable.Entry? entry = null;
        _ = services.State.Transforms?.TryGetEntry(shape, out entry);
        DeclaredTransform? read = entry?.ReadTransform;
        bool unchanged = read is not null && read == transform;
        Point2D? offset = transform.Offset;
        Size2D? extent = transform.Extent;
        if (!unchanged)
        {
            Complete(services, shape, ref offset, ref extent);
        }

        PptxXmlWriter writer = services.Writer;
        writer.StartElement(prefix, localName, s_order);
        WriteRotationAndFlips(services, shape, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical, read?.Rotation, read?.FlipHorizontal, read?.FlipVertical);
        List<PreservedPayload> kept = ShapeWriteServices.Resolve(shape, entry?.Preserved);
        services.WriteAttributes(kept);
        var children = new PreservedChildWriter(services, kept);
        WritePoint(services, children, "off", offset);
        WriteSize(services, children, "ext", extent);
        children.Finish();
        writer.EndElement();
    }

    /// <summary>Writes the transform of a group, <c>a:xfrm</c> in <c>p:grpSpPr</c>.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="group">The group.</param>
    /// <param name="transform">The transform.</param>
    public static void WriteGroup(ShapeWriteServices services, GroupShape group, DeclaredGroupTransform transform)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(transform);
        ShapeTransformTable.Entry? entry = null;
        _ = services.State.Transforms?.TryGetEntry(group, out entry);
        DeclaredGroupTransform? read = entry?.ReadGroupTransform;
        bool unchanged = read is not null && read == transform;
        Point2D? offset = transform.Offset;
        Size2D? extent = transform.Extent;
        Point2D? childOffset = transform.ChildOffset;
        Size2D? childExtent = transform.ChildExtent;
        if (!unchanged)
        {
            Complete(services, group, ref offset, ref extent);
            CompleteChildSpace(extent, ref childOffset, ref childExtent);
        }

        PptxXmlWriter writer = services.Writer;
        writer.StartElement("a", "xfrm", s_order);
        WriteRotationAndFlips(services, group, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical, read?.Rotation, read?.FlipHorizontal, read?.FlipVertical);
        List<PreservedPayload> kept = ShapeWriteServices.Resolve(group, entry?.Preserved);
        services.WriteAttributes(kept);
        var children = new PreservedChildWriter(services, kept);
        WritePoint(services, children, "off", offset);
        WriteSize(services, children, "ext", extent);
        WritePoint(services, children, "chOff", childOffset);
        WriteSize(services, children, "chExt", childExtent);
        children.Finish();
        writer.EndElement();
    }

    /// <summary>
    /// Completes a changed transform (SR-SHP-045): both <c>a:off</c> and <c>a:ext</c>, from the effective frame when the seams give one, else 0 for a shape that is not a
    /// placeholder; a placeholder without an effective frame keeps a missing component missing, because it inherits it.
    /// </summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="offset">The offset, completed in place.</param>
    /// <param name="extent">The extent, completed in place.</param>
    internal static void Complete(ShapeWriteServices services, Shape shape, ref Point2D? offset, ref Size2D? extent)
    {
        if (offset is not null && extent is not null)
        {
            return;
        }

        if (services.Seams.EffectiveFrames is { } frames)
        {
            ShapeFrame frame = frames.GetFrame(shape);
            offset ??= frame.Offset;
            extent ??= frame.Extent;
            return;
        }

        if (shape.Placeholder is not null)
        {
            return;
        }

        offset ??= new Point2D(Length.Zero, Length.Zero);
        extent ??= new Size2D(Length.Zero, Length.Zero);
    }

    /// <summary>
    /// Completes the child space of a changed group transform (SR-SHP-045) without moving the children. A group without <c>a:chOff</c> has its child space at (0, 0), and one without
    /// <c>a:chExt</c> does not scale its children (<see cref="PowerSharp.Shapes.Effective.EffectiveFrameResolver.GetChildSpace"/>, measured with PowerPoint 16.0), whatever size it has: the same
    /// group with the elements has the offset 0 and a child extent equal to the extent that is written, also after a resize. An extent of 0 gives a child extent of 0, which means the scale 1
    /// as well (FR-SHP-055).
    /// </summary>
    /// <param name="extent">The extent that is written, or <see langword="null"/> when none is; the child extent then stays missing too.</param>
    /// <param name="childOffset">The child offset, completed in place.</param>
    /// <param name="childExtent">The child extent, completed in place.</param>
    internal static void CompleteChildSpace(Size2D? extent, ref Point2D? childOffset, ref Size2D? childExtent)
    {
        childOffset ??= new Point2D(Length.Zero, Length.Zero);
        childExtent ??= extent;
    }

    /// <summary>
    /// Decides which of the declared rotation and flips are written although the file did not have them: those of a kind that renders them (SR-SHP-080), when they hold a value other
    /// than the default or hide the value of the placeholder that the shape inherits from (FR-SHP-058).
    /// </summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="rotation">The declared rotation, or <see langword="null"/>.</param>
    /// <param name="flipHorizontal">The declared horizontal flip, or <see langword="null"/>.</param>
    /// <param name="flipVertical">The declared vertical flip, or <see langword="null"/>.</param>
    /// <returns>Whether each of them is added.</returns>
    internal static (bool Rotation, bool FlipHorizontal, bool FlipVertical) GetAdded(
        ShapeWriteServices services,
        Shape shape,
        Angle? rotation,
        bool? flipHorizontal,
        bool? flipVertical)
    {
        if (!RotationSupport.Supports(shape.Kind) && !shape.HasReadRotation)
        {
            return default;
        }

        ShapeFrame inherited = default;
        if ((rotation == Angle.Zero || flipHorizontal == false || flipVertical == false) && shape.GetPlaceholderParent() is { } parent)
        {
            inherited = (services.Seams.EffectiveFrames ?? EffectiveFrameResolver.Default).GetFrame(parent);
        }

        return (
            rotation is { } angle && (angle != Angle.Zero || inherited.Rotation != Angle.Zero),
            flipHorizontal is { } horizontal && (horizontal || inherited.FlipHorizontal),
            flipVertical is { } vertical && (vertical || inherited.FlipVertical));
    }

    private static void WriteRotationAndFlips(
        ShapeWriteServices services,
        Shape shape,
        Angle? rotation,
        bool? flipHorizontal,
        bool? flipVertical,
        Angle? readRotation,
        bool? readFlipHorizontal,
        bool? readFlipVertical)
    {
        PptxXmlWriter writer = services.Writer;
        (bool addsRotation, bool addsFlipHorizontal, bool addsFlipVertical) = GetAdded(services, shape, rotation, flipHorizontal, flipVertical);
        if (rotation is { } rot && (readRotation is not null || addsRotation))
        {
            writer.WriteAngle("rot", rot, AngleType.Angle);
        }

        if (flipHorizontal is { } flipH && (readFlipHorizontal is not null || addsFlipHorizontal))
        {
            writer.WriteBoolean("flipH", flipH);
        }

        if (flipVertical is { } flipV && (readFlipVertical is not null || addsFlipVertical))
        {
            writer.WriteBoolean("flipV", flipV);
        }
    }

    private static void WritePoint(ShapeWriteServices services, PreservedChildWriter children, string localName, Point2D? point)
    {
        if (point is not { } value)
        {
            return;
        }

        children.Before(0, counting: true);
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("a", localName, s_pointOrder);
        writer.WriteCoordinate("x", value.X, CoordinateType.Coordinate);
        writer.WriteCoordinate("y", value.Y, CoordinateType.Coordinate);
        writer.EndElement();
        children.After(counting: true);
    }

    private static void WriteSize(ShapeWriteServices services, PreservedChildWriter children, string localName, Size2D? size)
    {
        if (size is not { } value)
        {
            return;
        }

        children.Before(0, counting: true);
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("a", localName, s_sizeOrder);
        writer.WriteCoordinate("cx", value.Width, CoordinateType.PositiveCoordinate);
        writer.WriteCoordinate("cy", value.Height, CoordinateType.PositiveCoordinate);
        writer.EndElement();
        children.After(counting: true);
    }
}
