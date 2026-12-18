// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// The transforms of the shapes of one part, keyed by shape: the model has no transform slot on <see cref="Shape"/> yet, so the readers of <c>a:xfrm</c>, <c>p:xfrm</c> and the
/// group transform put what they read here and the writer takes it from here (T09.02.07). Each entry also keeps the transform as it was read and the payloads that its element
/// kept, so that an unchanged transform is written as read and a changed one adds only what the model needs (SR-SHP-045, SR-SHP-080). Not thread-safe: one table belongs to
/// one read or write of a part.
/// </summary>
internal sealed class ShapeTransformTable
{
    private readonly Dictionary<Shape, Entry> _entries = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the number of shapes with a transform.</summary>
    public int Count => _entries.Count;

    /// <summary>Records the transform that was read for a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="read">What the reader returned.</param>
    public void SetRead(Shape shape, TransformRead read)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _entries[shape] = new Entry(read.Transform, null, read.Transform, null, read.Preserved.IsDefault ? [] : read.Preserved);
    }

    /// <summary>Records the transform that was read for a group.</summary>
    /// <param name="group">The group.</param>
    /// <param name="read">What the reader returned.</param>
    public void SetRead(GroupShape group, GroupTransformRead read)
    {
        ArgumentNullException.ThrowIfNull(group);
        _entries[group] = new Entry(null, read.Transform, null, read.Transform, read.Preserved.IsDefault ? [] : read.Preserved);
    }

    /// <summary>Sets the transform of a shape, keeping what the read recorded for it.</summary>
    /// <param name="shape">The shape; for a group, use <see cref="SetGroup"/>.</param>
    /// <param name="transform">The transform, or <see langword="null"/> to write none.</param>
    public void Set(Shape shape, DeclaredTransform? transform)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _entries[shape] = _entries.TryGetValue(shape, out Entry? entry)
            ? entry with { Transform = transform }
            : new Entry(transform, null, null, null, []);
    }

    /// <summary>Sets the transform of a group, keeping what the read recorded for it.</summary>
    /// <param name="group">The group.</param>
    /// <param name="transform">The transform, or <see langword="null"/> to write none.</param>
    public void SetGroup(GroupShape group, DeclaredGroupTransform? transform)
    {
        ArgumentNullException.ThrowIfNull(group);
        _entries[group] = _entries.TryGetValue(group, out Entry? entry)
            ? entry with { GroupTransform = transform }
            : new Entry(null, transform, null, null, []);
    }

    /// <summary>Gets the transform of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The transform, or <see langword="null"/> when the shape has none.</returns>
    public DeclaredTransform? Get(Shape shape)
    {
        return _entries.TryGetValue(shape, out Entry? entry) ? entry.Transform : null;
    }

    /// <summary>Gets the transform of a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The transform, or <see langword="null"/> when the group has none.</returns>
    public DeclaredGroupTransform? GetGroup(GroupShape group)
    {
        return _entries.TryGetValue(group, out Entry? entry) ? entry.GroupTransform : null;
    }

    /// <summary>Gets everything the table holds for a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="entry">The entry, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the shape has an entry.</returns>
    public bool TryGetEntry(Shape shape, [NotNullWhen(true)] out Entry? entry)
    {
        return _entries.TryGetValue(shape, out entry);
    }

    /// <summary>Moves the entry of a shape to another, as <see cref="NonVisualPropertiesReader.TransferPreservation"/> does when a staging shape is replaced.</summary>
    /// <param name="from">The shape that has the entry.</param>
    /// <param name="to">The shape that takes it over.</param>
    public void Transfer(Shape from, Shape to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (_entries.Remove(from, out Entry? entry))
        {
            _entries[to] = entry;
        }
    }

    /// <summary>Creates the reader of the <c>p:xfrm</c> of graphic frames that records into this table (<see cref="TransformReader.CreateGraphicFrameReader"/>).</summary>
    /// <returns>The reader, for <see cref="ShapeTreeSeams.RegisterChild"/>.</returns>
    public ShapeChildReader CreateGraphicFrameReader()
    {
        return TransformReader.CreateGraphicFrameReader(SetRead);
    }

    /// <summary>What the table holds for one shape.</summary>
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
/// inherits it. A group writes <c>a:chOff</c> and <c>a:chExt</c> too, as its offset and extent when it does not declare them (a child space equal to the frame).
/// </para>
/// <para>
/// <b>Rotation and flips.</b> <c>rot</c>, <c>flipH</c> and <c>flipV</c> are written when the transform declares them and they were in the file, or when they hold a value other
/// than their default and the kind renders them (<see cref="ShapeTreeWriter.SupportsRotation"/>); a table, chart, SmartArt or unknown frame never gets one it did not have
/// (SR-SHP-080).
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
        WriteRotationAndFlips(writer, shape, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical, read?.Rotation, read?.FlipHorizontal, read?.FlipVertical);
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
            childOffset ??= offset;
            childExtent ??= extent;
        }

        PptxXmlWriter writer = services.Writer;
        writer.StartElement("a", "xfrm", s_order);
        WriteRotationAndFlips(writer, group, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical, read?.Rotation, read?.FlipHorizontal, read?.FlipVertical);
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

    private static void WriteRotationAndFlips(
        PptxXmlWriter writer,
        Shape shape,
        Angle? rotation,
        bool? flipHorizontal,
        bool? flipVertical,
        Angle? readRotation,
        bool? readFlipHorizontal,
        bool? readFlipVertical)
    {
        bool supported = ShapeTreeWriter.SupportsRotation(shape.Kind);
        if (rotation is { } rot && (readRotation is not null || (supported && rot != Angle.Zero)))
        {
            writer.WriteAngle("rot", rot, AngleType.Angle);
        }

        if (flipHorizontal is { } flipH && (readFlipHorizontal is not null || (supported && flipH)))
        {
            writer.WriteBoolean("flipH", flipH);
        }

        if (flipVertical is { } flipV && (readFlipVertical is not null || (supported && flipV)))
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
