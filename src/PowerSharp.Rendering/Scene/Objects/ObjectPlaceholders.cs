// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Text;

namespace PowerSharp.Rendering.Scene;

// The team-authored placeholder drawings of spec 15 section 6.13, as vector content scaled to the frame of an element (RR-MED-002). The speaker icon of
// audio frames is AudioIcon.
internal static class ObjectPlaceholders
{
    private const int MaxLabelLength = 100;

    private static readonly SolidPaint s_dark = Solid(0x2B, 0x2B, 0x2B);
    private static readonly SolidPaint s_light = Solid(0xF2, 0xF2, 0xF2);
    private static readonly SolidPaint s_gray = Solid(0x7F, 0x7F, 0x7F);
    private static readonly SolidPaint s_white = Solid(0xFF, 0xFF, 0xFF);
    private static readonly StrokeStyle s_thin = new(0.75f);

    // A dark rectangle with a centred play triangle of 20% of the short side.
    internal static void Video(ElementContext element)
    {
        SizeF size = element.Size;
        if (!IsDrawable(size))
        {
            return;
        }

        using BuilderScope transform = element.Builder.Transform(element.Transform);
        Fill(element.Builder, Box(0, 0, size.Width, size.Height), s_dark);
        float side = MathF.Min(size.Width, size.Height) * 0.2f;
        var center = new Vector2(size.Width / 2f, size.Height / 2f);
        Fill(element.Builder, Polygon(center + new Vector2(-side * 0.4f, -side / 2f), center + new Vector2(side * 0.6f, 0), center + new Vector2(-side * 0.4f, side / 2f)), s_white);
    }

    // A light rectangle with a document glyph and the label or ProgID.
    internal static void Ole(ElementContext element, string? label)
    {
        SizeF size = element.Size;
        if (!IsDrawable(size))
        {
            return;
        }

        float side = MathF.Min(size.Width, size.Height);
        float height = side * 0.45f;
        float width = height * 0.75f;
        float left = (size.Width - width) / 2f;
        float top = (size.Height - height) / 2f - (side * 0.1f);
        float fold = width * 0.3f;
        using (element.Builder.Transform(element.Transform))
        {
            Fill(element.Builder, Box(0, 0, size.Width, size.Height), s_light);
            Stroke(element.Builder, Box(0, 0, size.Width, size.Height), s_gray);
            Path sheet = Polygon(new(left, top), new(left + width - fold, top), new(left + width, top + fold), new(left + width, top + height), new(left, top + height));
            Fill(element.Builder, sheet, s_white);
            Stroke(element.Builder, sheet, s_gray);
            Stroke(element.Builder, Polygon(new(left + width - fold, top), new(left + width - fold, top + fold), new(left + width, top + fold)), s_gray);
        }

        float below = top + height;
        Label(element, label, new RectangleF(0, below, size.Width, size.Height - below));
    }

    // An outlined rectangle with the name of the control.
    internal static void Control(ElementContext element, string? name)
    {
        SizeF size = element.Size;
        if (!IsDrawable(size))
        {
            return;
        }

        using (element.Builder.Transform(element.Transform))
        {
            Stroke(element.Builder, Box(0, 0, size.Width, size.Height), s_gray);
        }

        Label(element, name, new RectangleF(0, 0, size.Width, size.Height));
    }

    // A cube seen from above and the right.
    internal static void Model3D(ElementContext element)
    {
        SizeF size = element.Size;
        if (!IsDrawable(size))
        {
            return;
        }

        float unit = MathF.Min(size.Width, size.Height) / 100f;
        var center = new Vector2(size.Width / 2f, size.Height / 2f);
        Vector2 At(float x, float y)
        {
            return center + (new Vector2(x, y) * unit);
        }

        using BuilderScope transform = element.Builder.Transform(element.Transform);
        Fill(element.Builder, Box(0, 0, size.Width, size.Height), s_light);
        Stroke(element.Builder, Box(0, 0, size.Width, size.Height), s_gray);
        foreach (Path face in new[]
        {
            Polygon(At(0, -30), At(26, -15), At(0, 0), At(-26, -15)),
            Polygon(At(-26, -15), At(0, 0), At(0, 30), At(-26, 15)),
            Polygon(At(0, 0), At(26, -15), At(26, 15), At(0, 30)),
        })
        {
            Stroke(element.Builder, face, s_dark);
        }
    }

    // A camera on a dark background.
    internal static void Camera(ElementContext element)
    {
        SizeF size = element.Size;
        if (!IsDrawable(size))
        {
            return;
        }

        float unit = MathF.Min(size.Width, size.Height) / 100f;
        var center = new Vector2(size.Width / 2f, size.Height / 2f);
        Vector2 At(float x, float y)
        {
            return center + (new Vector2(x, y) * unit);
        }

        using BuilderScope transform = element.Builder.Transform(element.Transform);
        Fill(element.Builder, Box(0, 0, size.Width, size.Height), s_dark);
        Fill(element.Builder, Polygon(At(-24, -13), At(10, -13), At(10, 13), At(-24, 13)), s_white);
        Fill(element.Builder, Polygon(At(10, -3), At(24, -12), At(24, 12), At(10, 3)), s_white);
    }

    // A shape that exists only while an element is drawn: it has the theme of the page of the element and is drawn at a place of its own.
    internal static ElementContext Detached(ElementContext element, AutoShape shape, Matrix3x2 transform, SizeF size)
    {
        shape.AttachTo(element.Shape);
        return new ElementContext(element.Page, shape, element.Ref, transform, size);
    }

    private static void Label(ElementContext element, string? text, RectangleF area)
    {
        if (string.IsNullOrWhiteSpace(text) || area.Width <= 0 || area.Height <= 0 || element.Page.Components.Text is not { } emitter)
        {
            return;
        }

        var shape = new AutoShape();
        TextBody body = shape.EnsureTextBody();
        body.SetText(text.Length > MaxLabelLength ? text[..MaxLabelLength] : text);
        body.Properties.Anchor = TextAnchor.Center;
        body.ApplyRunFormat(new RunFormatPatch { Size = Length.FromPoints(10) });
        body.ApplyParagraphFormat(new ParagraphFormatPatch { Alignment = TextAlignment.Center });
        ElementContext label = Detached(element, shape, Matrix3x2.CreateTranslation(area.X, area.Y) * element.Transform, area.Size);
        using var scope = EmissionScope.Open(element.Builder);
        emitter.Emit(label);
    }

    private static bool IsDrawable(SizeF size)
    {
        return size.Width > 0 && size.Height > 0;
    }

    private static Path Box(float x, float y, float width, float height)
    {
        return Polygon(new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height));
    }

    private static Path Polygon(params ReadOnlySpan<Vector2> points)
    {
        var path = new PathBuilder();
        _ = path.MoveTo(points[0]);
        foreach (Vector2 point in points[1..])
        {
            _ = path.LineTo(point);
        }

        return path.Close().ToPath();
    }

    private static void Fill(DisplayListBuilder builder, Path path, Paint paint)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(paint));
    }

    private static void Stroke(DisplayListBuilder builder, Path path, Paint paint)
    {
        builder.StrokePath(builder.AddPath(path), builder.AddStroke(s_thin), builder.AddPaint(paint));
    }

    private static SolidPaint Solid(byte red, byte green, byte blue)
    {
        return new SolidPaint(new ColorF(red / 255f, green / 255f, blue / 255f, 1f));
    }
}
