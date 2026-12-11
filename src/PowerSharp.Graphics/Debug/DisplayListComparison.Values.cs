// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Debug;

// The comparison of values (spec 03 section 9, FR-DLS-094). Every method compares at the resolution of the text format and, when the two
// values differ, records the leaf and the two values as text and returns false; a leaf that is empty names the segment that is on top of the
// stack of fields.
internal sealed partial class DisplayListComparison
{
    private bool Num(float a, float b, string leaf)
    {
        return PsdlNumber.SameNumber(a, b) || Fail(leaf, PsdlNumber.ToText(a), PsdlNumber.ToText(b));
    }

    private bool Int(long a, long b, string leaf)
    {
        return a == b || Fail(leaf, a.ToString(CultureInfo.InvariantCulture), b.ToString(CultureInfo.InvariantCulture));
    }

    private bool Count(int a, int b, string name)
    {
        return a == b || Fail(name + ".count", a.ToString(CultureInfo.InvariantCulture), b.ToString(CultureInfo.InvariantCulture));
    }

    private bool Flag(bool a, bool b, string leaf)
    {
        return a == b || Fail(leaf, a ? "true" : "false", b ? "true" : "false");
    }

    private bool Name<T>(T a, T b, string leaf)
        where T : struct, Enum
    {
        return EqualityComparer<T>.Default.Equals(a, b) || Fail(leaf, a.ToString(), b.ToString());
    }

    private bool Str(string? a, string? b, string leaf)
    {
        return string.Equals(a, b, StringComparison.Ordinal) || Fail(leaf, Quote(a), Quote(b));
    }

    private bool Pt(PointF a, PointF b, string leaf)
    {
        return (PsdlNumber.SameNumber(a.X, b.X) && PsdlNumber.SameNumber(a.Y, b.Y)) || Fail(leaf, Text(a), Text(b));
    }

    private bool Vec(Vector2 a, Vector2 b, string leaf)
    {
        return (PsdlNumber.SameNumber(a.X, b.X) && PsdlNumber.SameNumber(a.Y, b.Y)) || Fail(leaf, Text(new PointF(a.X, a.Y)), Text(new PointF(b.X, b.Y)));
    }

    private bool Size(SizeF a, SizeF b, string leaf)
    {
        return (PsdlNumber.SameNumber(a.Width, b.Width) && PsdlNumber.SameNumber(a.Height, b.Height)) || Fail(leaf, Text(a), Text(b));
    }

    private bool PixelSize(Size2I a, Size2I b, string leaf)
    {
        return (a.Width == b.Width && a.Height == b.Height)
            || Fail(leaf, "(" + a.Width.ToString(CultureInfo.InvariantCulture) + " " + a.Height.ToString(CultureInfo.InvariantCulture) + ")", "(" + b.Width.ToString(CultureInfo.InvariantCulture) + " " + b.Height.ToString(CultureInfo.InvariantCulture) + ")");
    }

    private bool Rect(RectangleF a, RectangleF b, string leaf)
    {
        return (PsdlNumber.SameNumber(a.X, b.X)
            && PsdlNumber.SameNumber(a.Y, b.Y)
            && PsdlNumber.SameNumber(a.Width, b.Width)
            && PsdlNumber.SameNumber(a.Height, b.Height))
            || Fail(leaf, Text(a), Text(b));
    }

    private bool Matrix(Matrix3x2 a, Matrix3x2 b, string leaf)
    {
        return (PsdlNumber.SameNumber(a.M11, b.M11)
            && PsdlNumber.SameNumber(a.M12, b.M12)
            && PsdlNumber.SameNumber(a.M21, b.M21)
            && PsdlNumber.SameNumber(a.M22, b.M22)
            && PsdlNumber.SameNumber(a.M31, b.M31)
            && PsdlNumber.SameNumber(a.M32, b.M32))
            || Fail(leaf, Text(a), Text(b));
    }

    private bool Color(ColorF a, ColorF b, string leaf)
    {
        return (PsdlNumber.SameNumber(a.R, b.R)
            && PsdlNumber.SameNumber(a.G, b.G)
            && PsdlNumber.SameNumber(a.B, b.B)
            && PsdlNumber.SameNumber(a.A, b.A))
            || Fail(leaf, Text(a), Text(b));
    }

    private bool OptionalColor(ColorF? a, ColorF? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return Color(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is { } p ? Text(p) : "none", b is { } q ? Text(q) : "none");
    }

    private bool OptionalRect(RectangleF? a, RectangleF? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return Rect(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is { } p ? Text(p) : "none", b is { } q ? Text(q) : "none");
    }

    private bool OptionalSize(SizeF? a, SizeF? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return Size(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is { } p ? Text(p) : "none", b is { } q ? Text(q) : "none");
    }

    private bool Blob(BlobId a, BlobId b, string leaf)
    {
        return a.Equals(b) || Fail(leaf, BlobText(a), BlobText(b));
    }

    private bool OptionalBlob(BlobId? a, BlobId? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return Blob(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is { } p ? BlobText(p) : "none", b is { } q ? BlobText(q) : "none");
    }

    // Compares two byte sequences: their lengths, then the bytes in order.
    private bool Bytes(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, string name)
    {
        if (a.Length != b.Length)
        {
            return Fail(name + ".count", a.Length.ToString(CultureInfo.InvariantCulture), b.Length.ToString(CultureInfo.InvariantCulture));
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
            {
                Push(name, i);
                return Fail(string.Empty, a[i].ToString(CultureInfo.InvariantCulture), b[i].ToString(CultureInfo.InvariantCulture));
            }
        }

        return true;
    }

    private static string Quote(string? value)
    {
        return value is null ? "none" : "\"" + value + "\"";
    }

    private static string BlobText(BlobId id)
    {
        return "sha256:" + id.ToString();
    }

    private static string Text(PointF point)
    {
        return "(" + PsdlNumber.ToText(point.X) + " " + PsdlNumber.ToText(point.Y) + ")";
    }

    private static string Text(SizeF size)
    {
        return "(" + PsdlNumber.ToText(size.Width) + " " + PsdlNumber.ToText(size.Height) + ")";
    }

    private static string Text(RectangleF rect)
    {
        return "(" + PsdlNumber.ToText(rect.X) + " " + PsdlNumber.ToText(rect.Y) + " " + PsdlNumber.ToText(rect.Width) + " " + PsdlNumber.ToText(rect.Height) + ")";
    }

    private static string Text(Matrix3x2 m)
    {
        return "[" + PsdlNumber.ToText(m.M11) + " " + PsdlNumber.ToText(m.M12) + " " + PsdlNumber.ToText(m.M21) + " " + PsdlNumber.ToText(m.M22) + " "
            + PsdlNumber.ToText(m.M31) + " " + PsdlNumber.ToText(m.M32) + "]";
    }

    private static string Text(ColorF c)
    {
        return "rgba(" + PsdlNumber.ToText(c.R) + " " + PsdlNumber.ToText(c.G) + " " + PsdlNumber.ToText(c.B) + " " + PsdlNumber.ToText(c.A) + ")";
    }
}
