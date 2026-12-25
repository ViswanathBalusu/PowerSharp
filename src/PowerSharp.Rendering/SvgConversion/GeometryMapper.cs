// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>A path of the image as custom geometry: the points on the slide in EMU, and the frame around them.</summary>
internal readonly struct GeometryMapper
{
    private readonly Graphics.Paths.Path _path;
    private readonly Matrix3x2 _transform;
    private readonly double _x;
    private readonly double _y;
    private readonly double _scaleX;
    private readonly double _scaleY;

    internal GeometryMapper(Graphics.Paths.Path path, Matrix3x2 transform, double x, double y, double scaleX, double scaleY)
    {
        (_path, _transform, _x, _y, _scaleX, _scaleY) = (path, transform, x, y, scaleX, scaleY);
        double left = double.MaxValue;
        double top = double.MaxValue;
        double right = double.MinValue;
        double bottom = double.MinValue;
        foreach (Graphics.Paths.Subpath subpath in path.EnumerateSubpaths())
        {
            foreach (Vector2 point in subpath.Points)
            {
                (double px, double py) = Map(point);
                (left, top, right, bottom) = (Math.Min(left, px), Math.Min(top, py), Math.Max(right, px), Math.Max(bottom, py));
            }
        }

        IsEmpty = left > right;
        Frame = IsEmpty
            ? default
            : new Rect2D(
                Emu(left),
                Emu(top),
                new Length(Math.Max(Emu(right).Emu - Emu(left).Emu, 0)),
                new Length(Math.Max(Emu(bottom).Emu - Emu(top).Emu, 0)));
    }

    internal bool IsEmpty { get; }

    internal Rect2D Frame { get; }

    /// <summary>Adds a shape with this geometry.</summary>
    internal AutoShape AddTo(ShapeCollection target, bool filled, bool stroked)
    {
        Rect2D frame = Frame;
        AutoShape shape = target.AddAutoShape(PresetShape.Rectangle, frame);
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder()
            .BeginPath(new Length(Math.Max(frame.Width.Emu, 1)), new Length(Math.Max(frame.Height.Emu, 1)), filled ? PathFillMode.Normal : PathFillMode.None, stroked);
        foreach (Graphics.Paths.Subpath subpath in _path.EnumerateSubpaths())
        {
            int next = 0;
            foreach (Graphics.Paths.PathVerb verb in subpath.Verbs)
            {
                switch (verb)
                {
                    case Graphics.Paths.PathVerb.MoveTo:
                        (Length mx, Length my) = Local(subpath.Points[next++]);
                        _ = builder.MoveTo(mx, my);
                        break;
                    case Graphics.Paths.PathVerb.LineTo:
                        (Length lx, Length ly) = Local(subpath.Points[next++]);
                        _ = builder.LineTo(lx, ly);
                        break;
                    case Graphics.Paths.PathVerb.QuadTo:
                        (Length qx, Length qy) = Local(subpath.Points[next++]);
                        (Length ex, Length ey) = Local(subpath.Points[next++]);
                        _ = builder.QuadraticBezierTo(qx, qy, ex, ey);
                        break;
                    case Graphics.Paths.PathVerb.CubicTo:
                        (Length ax, Length ay) = Local(subpath.Points[next++]);
                        (Length bx, Length by) = Local(subpath.Points[next++]);
                        (Length cx, Length cy) = Local(subpath.Points[next++]);
                        _ = builder.CubicBezierTo(ax, ay, bx, by, cx, cy);
                        break;
                    default:
                        _ = builder.Close();
                        break;
                }
            }
        }

        shape.Geometry = builder.EndPath().Build();
        return shape;
    }

    private static Length Emu(double value)
    {
        return new Length((long)Math.Round(value, MidpointRounding.ToEven));
    }

    private (double X, double Y) Map(Vector2 point)
    {
        var page = Vector2.Transform(point, _transform);
        return (_x + (page.X * _scaleX), _y + (page.Y * _scaleY));
    }

    private (Length X, Length Y) Local(Vector2 point)
    {
        (double px, double py) = Map(point);
        return (new Length(Emu(px).Emu - Frame.X.Emu), new Length(Emu(py).Emu - Frame.Y.Emu));
    }
}
