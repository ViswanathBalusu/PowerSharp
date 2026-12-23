// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>The edges of an anchor in the unit of its coordinate space.</summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">The right edge.</param>
/// <param name="Bottom">The bottom edge.</param>
internal readonly record struct AnchorBox(int Left, int Top, int Right, int Bottom);

/// <summary>Turns the anchors of shapes and the coordinate spaces of groups into transforms (FR-PPT-132 to 134, SR-PPT-002, T22.08.02).</summary>
internal static class AnchorMapper
{
    /// <summary>The EMU of one master unit of 1/576 inch.</summary>
    internal const double EmuPerMasterUnit = 1587.5;

    private const int SmallRectLength = 8;
    private const int RectLength = 16;
    private const long FullCircle = 21_600_000;
    private const long FullCircleFixed = 360L << 16;

    /// <summary>
    /// Reads an <c>OfficeArtClientAnchor</c>: a <c>SmallRectStruct</c> of 8 bytes or a <c>RectStruct</c> of 16, both in the order top, left,
    /// right, bottom ([MS-PPT] 2.7.1, 2.12.7 and 2.12.8), in master units.
    /// </summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="record">The anchor record.</param>
    /// <param name="box">The edges in master units.</param>
    /// <returns><see langword="false"/> when the record is too short, which the reader reports.</returns>
    internal static bool TryReadClientAnchor(RecordReader reader, in RecordEntry record, out AnchorBox box)
    {
        box = default;
        int length = record.BodyLength >= RectLength ? RectLength : SmallRectLength;
        if (!reader.TryGetBody(record, length, out ReadOnlySequence<byte> body))
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[RectLength];
        body.Slice(0, length).CopyTo(bytes);
        box = length == RectLength
            ? new AnchorBox(Int32(bytes, 1), Int32(bytes, 0), Int32(bytes, 2), Int32(bytes, 3))
            : new AnchorBox(Int16(bytes, 1), Int16(bytes, 0), Int16(bytes, 2), Int16(bytes, 3));
        return true;
    }

    /// <summary>
    /// Reads an <c>OfficeArtChildAnchor</c> or an <c>OfficeArtFSPGR</c>: left, top, right, bottom in the units of the group's coordinate space
    /// ([MS-ODRAW] 2.2.39 and 2.2.38).
    /// </summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="record">The record.</param>
    /// <param name="box">The edges.</param>
    /// <returns><see langword="false"/> when the record is too short, which the reader reports.</returns>
    internal static bool TryReadChildSpace(RecordReader reader, in RecordEntry record, out AnchorBox box)
    {
        box = default;
        if (!reader.TryGetBody(record, RectLength, out ReadOnlySequence<byte> body))
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[RectLength];
        body.Slice(0, RectLength).CopyTo(bytes);
        box = new AnchorBox(Int32(bytes, 0), Int32(bytes, 1), Int32(bytes, 2), Int32(bytes, 3));
        return true;
    }

    /// <summary>Converts an angle of 16.16 degrees to 60,000ths of a degree in [0°, 360°) (SR-PPT-002).</summary>
    /// <param name="fixedDegrees">The angle.</param>
    /// <returns>The angle.</returns>
    internal static Angle ToAngle(long fixedDegrees)
    {
        long wrapped = ((fixedDegrees % FullCircleFixed) + FullCircleFixed) % FullCircleFixed;
        long units = ((wrapped * Angle.UnitsPerDegree) + 0x8000) >> 16;
        return new Angle((int)(units % FullCircle));
    }

    /// <summary>
    /// Tells whether the anchor of a shape with this rotation has its width and height swapped: in [45°, 135°) and in [225°, 315°)
    /// (FR-PPT-134).
    /// </summary>
    /// <param name="fixedDegrees">The rotation in 16.16 degrees.</param>
    /// <returns><see langword="true"/> when the anchor is the box of the shape turned by a right angle.</returns>
    internal static bool IsSwapped(int fixedDegrees)
    {
        long wrapped = (((long)fixedDegrees % FullCircleFixed) + FullCircleFixed) % FullCircleFixed;
        long half = wrapped % (180L << 16);
        return half >= 45L << 16 && half < 135L << 16;
    }

    /// <summary>
    /// Converts the stored rotation to the clockwise rotation of the model. PowerPoint stores the opposite sign when exactly one flip is set,
    /// because the binary format turns the shape before it flips it and the model flips it first.
    /// </summary>
    /// <param name="fixedDegrees">The rotation in 16.16 degrees.</param>
    /// <param name="flags">The flags of the shape.</param>
    /// <returns>The rotation, normalized.</returns>
    internal static Angle ToRotation(int fixedDegrees, OfficeArtShapeFlags flags)
    {
        bool mirrored = ((flags & OfficeArtShapeFlags.FlipHorizontal) != 0) != ((flags & OfficeArtShapeFlags.FlipVertical) != 0);
        Angle angle = ToAngle(fixedDegrees);
        return mirrored && angle.Units != 0 ? new Angle((int)(FullCircle - angle.Units)) : angle;
    }

    /// <summary>Converts an anchor to the frame of a shape: edges to offset and extent, with the swap about the center undone.</summary>
    /// <param name="box">The anchor.</param>
    /// <param name="unit">The EMU, or the units of the child space, of one unit of the anchor.</param>
    /// <param name="fixedDegrees">The rotation in 16.16 degrees.</param>
    /// <returns>The offset and the extent before rotation.</returns>
    internal static (Point2D Offset, Size2D Extent) ToFrame(in AnchorBox box, double unit, int fixedDegrees)
    {
        double left = Math.Min(box.Left, box.Right) * unit;
        double top = Math.Min(box.Top, box.Bottom) * unit;
        double width = Math.Abs((long)box.Right - box.Left) * unit;
        double height = Math.Abs((long)box.Bottom - box.Top) * unit;
        if (IsSwapped(fixedDegrees))
        {
            left += (width - height) / 2;
            top += (height - width) / 2;
            (width, height) = (height, width);
        }

        // PowerPoint rounds the edges and takes the extent between them.
        long x = Round(left);
        long y = Round(top);
        return (new Point2D(new Length(x), new Length(y)), new Size2D(new Length(Round(left + width) - x), new Length(Round(top + height) - y)));
    }

    /// <summary>Gets the anchor of a shape as offset and extent, with the unit that its place in the drawing gives it.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="inGroup">Whether the shape is a child of a group other than the patriarch.</param>
    /// <returns>The frame, or <see langword="null"/> when the shape has no readable anchor.</returns>
    internal static (Point2D Offset, Size2D Extent)? GetFrame(RecordReader reader, OfficeArtShape shape, bool inGroup)
    {
        int rotation = shape.Properties.GetInt32(PropertyIds.Rotation, 0);
        if (inGroup && shape.ChildAnchor is RecordEntry child)
        {
            return TryReadChildSpace(reader, child, out AnchorBox space) ? ToFrame(space, 1, rotation) : null;
        }

        return shape.ClientAnchor is RecordEntry client && TryReadClientAnchor(reader, client, out AnchorBox box) ? ToFrame(box, EmuPerMasterUnit, rotation) : null;
    }

    /// <summary>Makes the transform of a shape that is no group.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="inGroup">Whether the shape is a child of a group other than the patriarch.</param>
    /// <returns>The transform; <see langword="null"/> when the shape declares none.</returns>
    internal static DeclaredTransform? MapShape(RecordReader reader, OfficeArtShape shape, bool inGroup)
    {
        (Point2D Offset, Size2D Extent)? frame = GetFrame(reader, shape, inGroup);
        (Angle? rotation, bool? flipHorizontal, bool? flipVertical) = GetTurn(shape);
        var transform = new DeclaredTransform(frame?.Offset, frame?.Extent, rotation, flipHorizontal, flipVertical);
        return transform.IsEmpty ? null : transform;
    }

    /// <summary>Makes the transform of a group with the coordinate space of its children (FR-PPT-132).</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="shape">The group shape.</param>
    /// <param name="inGroup">Whether the group is a child of a group other than the patriarch.</param>
    /// <returns>The transform; <see langword="null"/> when the group declares none.</returns>
    internal static DeclaredGroupTransform? MapGroup(RecordReader reader, OfficeArtShape shape, bool inGroup)
    {
        (Point2D Offset, Size2D Extent)? frame = GetFrame(reader, shape, inGroup);
        (Angle? rotation, bool? flipHorizontal, bool? flipVertical) = GetTurn(shape);
        (Point2D Offset, Size2D Extent)? children = shape.GroupSpace is RecordEntry record && TryReadChildSpace(reader, record, out AnchorBox space)
            ? ToFrame(space, 1, 0)
            : null;
        var transform = new DeclaredGroupTransform(frame?.Offset, frame?.Extent, children?.Offset, children?.Extent, rotation, flipHorizontal, flipVertical);
        return transform.IsEmpty ? null : transform;
    }

    private static (Angle? Rotation, bool? FlipHorizontal, bool? FlipVertical) GetTurn(OfficeArtShape shape)
    {
        Angle rotation = ToRotation(shape.Properties.GetInt32(PropertyIds.Rotation, 0), shape.Flags);
        return (
            rotation.Units == 0 ? null : rotation,
            shape.Is(OfficeArtShapeFlags.FlipHorizontal) ? true : null,
            shape.Is(OfficeArtShapeFlags.FlipVertical) ? true : null);
    }

    private static long Round(double value)
    {
        return (long)Math.Floor(value + 0.5);
    }

    private static int Int32(ReadOnlySpan<byte> bytes, int index)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(bytes[(index * sizeof(int))..]);
    }

    private static int Int16(ReadOnlySpan<byte> bytes, int index)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(bytes[(index * sizeof(short))..]);
    }
}
