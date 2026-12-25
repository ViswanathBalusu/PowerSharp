// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO.Hashing;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// Writes the canonical byte form of a display-list resource and hashes it with <see cref="XxHash3"/>, for structural interning
/// (spec 03 section 4, FR-DLS-011, FR-DLS-014).
/// </summary>
/// <remarks>
/// <para>
/// The canonical form covers paths, stroke styles, paints, image resources and glyph runs. It is little-endian on every platform and
/// starts with a byte that names the kind of resource. A <see langword="float"/> is written as its IEEE 754 bit pattern, so <c>0</c> and
/// <c>-0</c> differ and NaN payloads are kept: two resources have equal canonical forms exactly when every compared field has the same
/// bits, which is the "exact float bit equality and no tolerance" of FR-DLS-014. Every sequence is preceded by its length and every
/// optional value by a presence byte, so the form of one resource can never be the form of a different one. Enumerations are written
/// as their 32-bit values, strings as their UTF-16 code units, resource IDs as their indices, and blob IDs and content hashes as their
/// bytes. Values that are derived from other fields (the dash pattern length, the subpath count, cached bounds) are not written.
/// </para>
/// <para>
/// Two parts are not in the form. The image effects of an <see cref="ImageResource"/> are written as their count only, because the
/// effect records of T03.06.02 define their own value equality; <see cref="SameOutsideCanonicalForm"/> compares them, so interning still
/// tells images with different effects apart. The font face of a <see cref="GlyphRun"/> is written as its
/// <see cref="FontFaceIdentity"/>, which is how glyph runs compare (faces with equal identities draw alike, see
/// <see cref="IFontFaceRef"/>).
/// </para>
/// <para>
/// The hash is <see cref="XxHash3"/> with seed 0 over the canonical form, so it is the same in every process and on every platform;
/// <see cref="string.GetHashCode()"/> and <see cref="HashCode"/>, which are randomized per process, are not used. The form is written
/// to memory of the caller, mostly on its stack, and to an array of the shared pool when it is longer; <see cref="Dispose"/> gives that back.
/// </para>
/// </remarks>
internal ref struct StructuralHasher
{
    /// <summary>The bytes that a caller puts on its stack: enough for all resources but long paths and texts.</summary>
    internal const int ScratchLength = 512;

    private const byte PathTag = 1;
    private const byte StrokeTag = 2;
    private const byte PaintTag = 3;
    private const byte ImageTag = 4;
    private const byte GlyphRunTag = 5;

    private Span<byte> _buffer;
    private byte[]? _rented;
    private int _length;

    /// <summary>Creates a writer.</summary>
    /// <param name="scratch">The memory that it writes to first; it may be empty and may hold anything.</param>
    internal StructuralHasher(Span<byte> scratch)
    {
        _buffer = scratch;
    }

    /// <summary>Gets the canonical form written since the last <see cref="TryWrite"/>.</summary>
    internal readonly ReadOnlySpan<byte> Written => _buffer[.._length];

    /// <summary>Gives the array back that a long form needed. <see cref="Written"/> is not valid any more.</summary>
    internal void Dispose()
    {
        byte[]? rented = _rented;
        this = default;
        if (rented is not null)
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Hashes a canonical form with <see cref="XxHash3"/> and seed 0.</summary>
    /// <param name="canonical">The canonical form.</param>
    /// <returns>The 64-bit hash, the same in every process.</returns>
    internal static ulong Hash(ReadOnlySpan<byte> canonical)
    {
        return XxHash3.HashToUInt64(canonical);
    }

    /// <summary>
    /// Tells whether two resources whose canonical forms are equal also agree on the parts that the form leaves out (the image
    /// effects of an <see cref="ImageResource"/>).
    /// </summary>
    /// <param name="left">The first resource.</param>
    /// <param name="right">The second resource, of the same kind.</param>
    /// <returns><see langword="true"/> when the resources are structurally equal, given that their canonical forms are.</returns>
    internal static bool SameOutsideCanonicalForm(object left, object right)
    {
        return left is not ImageResource image || (right is ImageResource other && image.Effects.Equals(other.Effects));
    }

    /// <summary>Replaces the buffer contents with the canonical form of a resource.</summary>
    /// <param name="resource">The resource.</param>
    /// <returns>
    /// <see langword="true"/> when the resource has a canonical form; <see langword="false"/> for a value of another type (a pending
    /// resource type of a later story), which is then compared by reference only.
    /// </returns>
    internal bool TryWrite(object resource)
    {
        _length = 0;
        switch (resource)
        {
            case Path path:
                WritePath(path);
                return true;
            case StrokeStyle stroke:
                WriteStroke(stroke);
                return true;
            case Paint paint:
                return TryWritePaint(paint);
            case ImageResource image:
                WriteImage(image);
                return true;
            case GlyphRun glyphRun:
                WriteGlyphRun(glyphRun);
                return true;
            default:
                return false;
        }
    }

    private void WritePath(Path path)
    {
        WriteByte(PathTag);
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        WriteInt32(verbs.Length);
        MemoryMarshal.AsBytes(verbs).CopyTo(Grow(verbs.Length));
        WriteSingles(MemoryMarshal.Cast<Vector2, float>(path.Points));
    }

    private void WriteStroke(StrokeStyle stroke)
    {
        WriteByte(StrokeTag);
        WriteSingle(stroke.Width);
        WriteInt32((int)stroke.Cap);
        WriteInt32((int)stroke.Join);
        WriteSingle(stroke.MiterLimit);
        WriteSingle(stroke.DashOffset);
        WriteBoolean(stroke.CapsOnDashes);
        WriteSingles(stroke.DashArray);
    }

    private bool TryWritePaint(Paint paint)
    {
        WriteByte(PaintTag);
        WriteInt32((int)paint.Kind);
        switch (paint)
        {
            case SolidPaint solid:
                WriteColor(solid.Color);
                return true;
            case LinearGradientPaint linear:
                WritePoint(linear.Start);
                WritePoint(linear.End);
                WriteGradient(linear.Stops, (int)linear.Extend, linear.Space, linear.AlphaInterpolation, linear.Transform);
                return true;
            case RadialGradientPaint radial:
                WritePoint(radial.FocalCenter);
                WriteSingle(radial.FocalRadius);
                WritePoint(radial.Center);
                WriteSingle(radial.Radius);
                WriteGradient(radial.Stops, (int)radial.Extend, radial.Space, radial.AlphaInterpolation, radial.Transform);
                return true;
            case SweepGradientPaint sweep:
                WritePoint(sweep.Center);
                WriteSingle(sweep.StartAngle);
                WriteSingle(sweep.EndAngle);
                WriteGradient(sweep.Stops, (int)sweep.Extend, sweep.Space, sweep.AlphaInterpolation, sweep.Transform);
                return true;
            case RectGradientPaint rect:
                WriteRectangle(rect.Focus);
                WriteRectangle(rect.Bounds);
                WriteGradient(rect.Stops, -1, rect.Space, rect.AlphaInterpolation, rect.Transform);
                return true;
            case ShapeGradientPaint shape:
                WriteInt32(shape.Boundary.Index);
                WriteRectangle(shape.Focus);
                WriteGradient(shape.Stops, -1, shape.Space, shape.AlphaInterpolation, shape.Transform);
                return true;
            case PatternPaint pattern:
                WriteOptionalIndex(pattern.TileSubList?.Index);
                WriteOptionalIndex(pattern.TileImage?.Index);
                WriteRectangle(pattern.TileRect);
                WriteMatrix(pattern.Transform);
                return true;
            case ImagePaint image:
                WriteInt32(image.Image.Index);
                WriteInt32((int)image.TileMode);
                WriteInt32((int)image.Alignment);
                WriteSingle(image.ScaleX);
                WriteSingle(image.ScaleY);
                WriteMatrix(image.Transform);
                return true;
            default:
                // The paint kinds are a closed set; a kind added later without a canonical form is stored without interning rather
                // than merged with a different paint.
                return false;
        }
    }

    private void WriteImage(ImageResource image)
    {
        WriteByte(ImageTag);
        image.Source.CopyTo(Grow(BlobId.ByteLength));
        WriteInt32((int)image.Format);
        WriteInt32(image.PixelSize.Width);
        WriteInt32(image.PixelSize.Height);
        WriteSingle(image.DpiX);
        WriteSingle(image.DpiY);
        WriteInt32((int)image.ColorSpace);
        if (image.IccProfile is { } profile)
        {
            WriteBoolean(true);
            profile.CopyTo(Grow(BlobId.ByteLength));
        }
        else
        {
            WriteBoolean(false);
        }

        WriteRectangle(image.Crop);
        WriteInt32(image.Effects.Count);
        WriteOptionalIndex(image.VectorContent?.Index);
        if (image.VectorSize is { } size)
        {
            WriteBoolean(true);
            WriteSingle(size.Width);
            WriteSingle(size.Height);
        }
        else
        {
            WriteBoolean(false);
        }
    }

    private void WriteGlyphRun(GlyphRun run)
    {
        WriteByte(GlyphRunTag);
        FontFaceIdentity face = run.Face.Identity;
        WriteString(face.Family);
        WriteInt32(face.Weight);
        WriteInt32((int)face.Stretch);
        WriteInt32((int)face.Style);
        WriteInt32(face.FaceIndex);
        ReadOnlySpan<byte> contentHash = face.ContentHash;
        WriteInt32(contentHash.Length);
        contentHash.CopyTo(Grow(contentHash.Length));

        WriteSingle(run.EmSize);
        ReadOnlySpan<uint> glyphIds = run.GlyphIds;
        WriteInt32(glyphIds.Length);
        foreach (uint glyphId in glyphIds)
        {
            WriteInt32(unchecked((int)glyphId));
        }

        WriteSingles(run.Positions.Advances);
        ReadOnlySpan<PointF> offsets = run.Positions.Offsets;
        WriteInt32(offsets.Length);
        foreach (PointF offset in offsets)
        {
            WritePoint(offset);
        }

        WritePoint(run.Origin);
        WriteInt32((int)run.Orientation);
        WriteInt32(run.BidiLevel);
        if (run.Language is { } language)
        {
            WriteBoolean(true);
            WriteString(language);
        }
        else
        {
            WriteBoolean(false);
        }

        WriteString(run.SourceText);
        ReadOnlySpan<GlyphCluster> clusters = run.Clusters;
        WriteInt32(clusters.Length);
        foreach (GlyphCluster cluster in clusters)
        {
            WriteInt32(cluster.Start);
            WriteInt32(cluster.Length);
        }

        ReadOnlySpan<VerticalGlyphForm> forms = run.GlyphForms;
        WriteInt32(forms.Length);
        foreach (VerticalGlyphForm form in forms)
        {
            WriteInt32((int)form);
        }

        // The synthetic style is part of the run (FR-DLS-063): equal runs have equal bold widths and oblique angles bit for bit.
        WriteSingle(run.SyntheticStyle.BoldWidth);
        WriteSingle(run.SyntheticStyle.ObliqueAngle);
    }

    // extend is -1 for the gradients that have no extend mode.
    private void WriteGradient(GradientStops stops, int extend, GradientSpace space, AlphaInterpolation alphaInterpolation, Matrix3x2 transform)
    {
        ReadOnlySpan<GradientStop> span = stops.AsSpan();
        WriteInt32(span.Length);
        foreach (GradientStop stop in span)
        {
            WriteSingle(stop.Offset);
            WriteColor(stop.Color);
        }

        WriteInt32(extend);
        WriteInt32((int)space);
        WriteInt32((int)alphaInterpolation);
        WriteMatrix(transform);
    }

    private void WriteOptionalIndex(int? index)
    {
        if (index is { } value)
        {
            WriteBoolean(true);
            WriteInt32(value);
        }
        else
        {
            WriteBoolean(false);
        }
    }

    private void WriteColor(ColorF color)
    {
        WriteSingle(color.R);
        WriteSingle(color.G);
        WriteSingle(color.B);
        WriteSingle(color.A);
    }

    private void WritePoint(PointF point)
    {
        WriteSingle(point.X);
        WriteSingle(point.Y);
    }

    private void WriteRectangle(RectangleF rectangle)
    {
        WriteSingle(rectangle.X);
        WriteSingle(rectangle.Y);
        WriteSingle(rectangle.Width);
        WriteSingle(rectangle.Height);
    }

    private void WriteMatrix(Matrix3x2 matrix)
    {
        WriteSingle(matrix.M11);
        WriteSingle(matrix.M12);
        WriteSingle(matrix.M21);
        WriteSingle(matrix.M22);
        WriteSingle(matrix.M31);
        WriteSingle(matrix.M32);
    }

    // The length in UTF-16 code units, then the code units; unpaired surrogates are kept as they are.
    private void WriteString(string text)
    {
        WriteInt32(text.Length);
        Span<byte> target = Grow(checked(text.Length * sizeof(char)));
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.AsBytes(text.AsSpan()).CopyTo(target);
            return;
        }

        for (int i = 0; i < text.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target[(i * sizeof(char))..], text[i]);
        }
    }

    // The count, then the bit pattern of each value.
    private void WriteSingles(ReadOnlySpan<float> values)
    {
        WriteInt32(values.Length);
        Span<byte> target = Grow(checked(values.Length * sizeof(float)));
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.AsBytes(values).CopyTo(target);
            return;
        }

        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(target[(i * sizeof(float))..], BitConverter.SingleToInt32Bits(values[i]));
        }
    }

    private void WriteSingle(float value)
    {
        WriteInt32(BitConverter.SingleToInt32Bits(value));
    }

    private void WriteBoolean(bool value)
    {
        WriteByte(value ? (byte)1 : (byte)0);
    }

    private void WriteByte(byte value)
    {
        Grow(1)[0] = value;
    }

    private void WriteInt32(int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Grow(sizeof(int)), value);
    }

    // Reserves count bytes at the end of the form and returns them.
    private Span<byte> Grow(int count)
    {
        int end = checked(_length + count);
        if (end > _buffer.Length)
        {
            byte[] larger = ArrayPool<byte>.Shared.Rent((int)Math.Min(Array.MaxLength, Math.Max((long)end, 2L * _buffer.Length)));
            Written.CopyTo(larger);
            byte[]? rented = _rented;
            _buffer = _rented = larger;
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        Span<byte> span = _buffer.Slice(_length, count);
        _length = end;
        return span;
    }
}
