// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Effects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>How a copy of the content, a shadow or a reflection, is placed; the fields are those of the effects of the display list.</summary>
internal readonly record struct CopyPlacement(float Distance, float Direction, float ScaleX, float ScaleY, float SkewX, float SkewY, RectAlignment Alignment);

/// <summary>
/// Converts the placement of effects from the axes of a shape to those of the page, where the display list measures them (spec 03 section 4.5).
/// </summary>
/// <param name="Transform">The matrix from the local box of the shape to the page; it turns, mirrors and moves.</param>
/// <param name="Size">The size of the local box.</param>
/// <param name="Outset">How far the content reaches beyond the box on every side: half of the line.</param>
internal readonly record struct EffectPlacement(Matrix3x2 Transform, SizeF Size, float Outset)
{
    /// <summary>The smallest scale of an axis; the display list accepts no zero, which a mirrored copy turned by 45° has.</summary>
    private const float SmallestScale = 1f / 256;

    /// <summary>
    /// Gets the area of the content in the local space when it is not the box, or <see langword="null"/>. The display list anchors copies to the
    /// area of the content; that of text is larger than the box its effects are anchored to.
    /// </summary>
    internal RectangleF? Content { get; init; }

    /// <summary>Gets the area of the content on the page when it is not the box, or <see langword="null"/>: an inner layer with its effects, for example.</summary>
    internal RectangleF? PageContent { get; init; }

    /// <summary>Gets the area on the page that a reflection fades over, or <see langword="null"/> for the box.</summary>
    internal RectangleF? FadeArea { get; init; }

    private bool HasOwnContent => Content is not null || PageContent is not null;

    private bool IsUpright => !HasOwnContent && Transform is { M11: 1, M12: 0, M21: 0, M22: 1 };

    /// <summary>Gets the rectangle around the content on the page.</summary>
    internal RectangleF GetBounds()
    {
        return PageContent ?? GetRectangle(
            Vector2.Transform(GetCenter() + GetShift(), Transform),
            GetPageHalf(Content is { } content ? new Vector2(content.Width / 2, content.Height / 2) : GetHalf()));
    }

    /// <summary>Gets the rectangle around the box with its line on the page.</summary>
    internal RectangleF GetBox()
    {
        return GetRectangle(Vector2.Transform(GetCenter(), Transform), GetPageHalf(GetHalf()));
    }

    /// <summary>
    /// Places a copy on the page. One that does not turn with the shape already has page axes. For one that does, the scale and skew around a
    /// point of the turned box become a scale and skew in page axes around the center, which the turned box shares with the upright rectangle
    /// around it, and an offset. The same is done when the content has another area than the box that holds the anchor.
    /// </summary>
    internal CopyPlacement Place(CopyPlacement copy, bool rotateWithShape)
    {
        if (IsUpright || !(rotateWithShape || HasOwnContent))
        {
            return copy;
        }

        if (rotateWithShape)
        {
            copy = copy with { Direction = EffectSpace.ToPageDirection(copy.Direction, Transform) };
        }

        if (copy is { ScaleX: 1, ScaleY: 1, SkewX: 0, SkewY: 0 })
        {
            return copy;
        }

        Matrix3x2 onPage = rotateWithShape ? GetPageMatrix(copy) : GetMatrix(copy);
        Vector2 anchor = GetAnchor(copy.Alignment);
        anchor = rotateWithShape ? Vector2.TransformNormal(anchor * GetHalf(), Transform) : anchor * GetPageHalf(GetHalf());
        anchor += GetMiddle(GetBox()) - GetMiddle(GetBounds());
        (double sin, double cos) = DeterministicMath.SinCos(copy.Direction);
        Vector2 offset = (copy.Distance * new Vector2((float)cos, (float)sin)) + anchor - Vector2.TransformNormal(anchor, onPage);
        float scaleX = AwayFromZero(onPage.M11);
        float scaleY = AwayFromZero(onPage.M22);
        return new CopyPlacement(
            offset.Length(),
            (float)DeterministicMath.Atan2(offset.Y, offset.X),
            scaleX,
            scaleY,
            (float)DeterministicMath.Atan(onPage.M21 / scaleY),
            (float)DeterministicMath.Atan(onPage.M12 / scaleX),
            RectAlignment.Center);
    }

    /// <summary>
    /// Converts a position on the fade of a reflection. The display list measures it along the upright rectangle around the content, which is
    /// longer than the turned content and can be larger than the area that the reflection fades over.
    /// </summary>
    internal float PlaceOnFade(float position, float direction, CopyPlacement copy, bool rotateWithShape)
    {
        if (IsUpright || !(rotateWithShape || HasOwnContent))
        {
            return position;
        }

        RectangleF bounds = GetBounds();
        RectangleF area = FadeArea ?? GetBox();
        Vector2 half = GetPageHalf(area);
        Matrix3x2 onPage = rotateWithShape ? GetPageMatrix(copy) : GetMatrix(copy);
        float pageDirection = rotateWithShape ? EffectSpace.ToPageDirection(direction, Transform) : direction;
        float faded = rotateWithShape
            ? GetExtent(GetHalf() + GetGrowth(half - GetPageHalf(GetHalf())), GetMatrix(copy), direction)
            : GetExtent(half, onPage, direction);
        float whole = GetExtent(GetPageHalf(bounds), onPage, pageDirection);

        // Seen from the middle of the content, the middle of the area is moved as the copy is.
        (double sin, double cos) = DeterministicMath.SinCos(pageDirection);
        var middle = Vector2.TransformNormal(GetMiddle(area) - GetMiddle(bounds), onPage);
        float moved = Vector2.Dot(middle, new Vector2((float)cos, (float)sin));
        return whole > 0 ? Math.Clamp(0.5f + ((((position - 0.5f) * faded) + moved) / whole), 0, 1) : position;
    }

    private static RectangleF GetRectangle(Vector2 center, Vector2 half)
    {
        return RectangleF.FromEdges(center.X - half.X, center.Y - half.Y, center.X + half.X, center.Y + half.Y);
    }

    private static Vector2 GetMiddle(RectangleF area)
    {
        return new Vector2(area.X + (area.Width / 2), area.Y + (area.Height / 2));
    }

    private static Vector2 GetPageHalf(RectangleF area)
    {
        return new Vector2(area.Width / 2, area.Height / 2);
    }

    /// <summary>Gets how much the half box grows along its own axes when the upright rectangle around it grows; exact for quarter turns.</summary>
    private Vector2 GetGrowth(Vector2 onPage)
    {
        return Matrix3x2.Invert(Transform, out Matrix3x2 toShape)
            ? Vector2.Max(default, new Vector2(
                (Math.Abs(toShape.M11) * onPage.X) + (Math.Abs(toShape.M21) * onPage.Y),
                (Math.Abs(toShape.M12) * onPage.X) + (Math.Abs(toShape.M22) * onPage.Y)))
            : default;
    }

    private Vector2 GetCenter()
    {
        return new Vector2(Size.Width / 2, Size.Height / 2);
    }

    /// <summary>Gets the way from the middle of the box to the middle of the content.</summary>
    private Vector2 GetShift()
    {
        return Content is { } content ? new Vector2(content.X + (content.Width / 2), content.Y + (content.Height / 2)) - GetCenter() : default;
    }

    private Vector2 GetHalf()
    {
        return new Vector2((Size.Width / 2) + Outset, (Size.Height / 2) + Outset);
    }

    private Vector2 GetPageHalf(Vector2 half)
    {
        return new Vector2(
            (Math.Abs(Transform.M11) * half.X) + (Math.Abs(Transform.M21) * half.Y),
            (Math.Abs(Transform.M12) * half.X) + (Math.Abs(Transform.M22) * half.Y));
    }

    private Matrix3x2 GetPageMatrix(CopyPlacement copy)
    {
        Matrix3x2 toPage = Transform with { M31 = 0, M32 = 0 };
        return Matrix3x2.Invert(toPage, out Matrix3x2 toShape) ? toShape * GetMatrix(copy) * toPage : GetMatrix(copy);
    }

    /// <summary>Scales, then skews: x moves by tan(skew x) times the scaled y, and the reverse.</summary>
    private static Matrix3x2 GetMatrix(CopyPlacement copy)
    {
        return new Matrix3x2(
            copy.ScaleX,
            (float)DeterministicMath.Tan(copy.SkewY) * copy.ScaleX,
            (float)DeterministicMath.Tan(copy.SkewX) * copy.ScaleY,
            copy.ScaleY,
            0,
            0);
    }

    private static float GetExtent(Vector2 half, Matrix3x2 matrix, float direction)
    {
        (double sin, double cos) = DeterministicMath.SinCos(direction);
        double alongX = half.X * ((matrix.M11 * cos) + (matrix.M12 * sin));
        double alongY = half.Y * ((matrix.M21 * cos) + (matrix.M22 * sin));
        return (float)(2 * (Math.Abs(alongX) + Math.Abs(alongY)));
    }

    private static Vector2 GetAnchor(RectAlignment alignment)
    {
        int index = (int)alignment;
        return new Vector2((index % 3) - 1, (index / 3) - 1);
    }

    private static float AwayFromZero(float scale)
    {
        return Math.Abs(scale) >= SmallestScale ? scale : scale < 0 ? -SmallestScale : SmallestScale;
    }
}
