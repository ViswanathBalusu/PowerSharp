// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A place or a direction in the space of a 3D chart: X to the right, Y upwards, Z away from the front.</summary>
internal readonly record struct ScenePoint(double X, double Y, double Z)
{
    public static ScenePoint operator +(ScenePoint a, ScenePoint b)
    {
        return new ScenePoint(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    }

    public static ScenePoint operator -(ScenePoint a, ScenePoint b)
    {
        return new ScenePoint(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    public static ScenePoint operator *(ScenePoint a, double factor)
    {
        return new ScenePoint(a.X * factor, a.Y * factor, a.Z * factor);
    }

    internal double Dot(ScenePoint other)
    {
        return (X * other.X) + (Y * other.Y) + (Z * other.Z);
    }

    internal ScenePoint Cross(ScenePoint other)
    {
        return new ScenePoint((Y * other.Z) - (Z * other.Y), (Z * other.X) - (X * other.Z), (X * other.Y) - (Y * other.X));
    }

    /// <summary>Gets the direction with the length 1, or the point itself when it has no length.</summary>
    internal ScenePoint Normalize()
    {
        double length = Math.Sqrt(Dot(this));
        return length > 0 && double.IsFinite(length) ? this * (1 / length) : this;
    }
}

/// <summary>The size of the box that a 3D chart fills.</summary>
/// <param name="Width">The size along X.</param>
/// <param name="Height">The size along Y.</param>
/// <param name="Depth">The size along Z.</param>
internal readonly record struct SceneBox(double Width, double Height, double Depth);

/// <summary>From where a 3D chart is seen (<c>c:view3D</c>).</summary>
/// <param name="RotationX">The elevation in degrees, from -90 to 90.</param>
/// <param name="RotationY">The rotation in degrees, from 0 to 360.</param>
/// <param name="Perspective">Twice the field of view in degrees, from 0 to 240.</param>
/// <param name="IsRightAngle">Whether the axes stay at right angles: the depth is drawn as a shift.</param>
/// <param name="IsClamped">Whether a declared number was out of its range (PS1711).</param>
internal sealed record ChartView(double RotationX, double RotationY, double Perspective, bool IsRightAngle, bool IsClamped = false)
{
    // The field of view is half of the number, and one of 180 degrees sees nothing.
    private const double MaxPerspective = 240;

    /// <summary>Gets the view from above that a contour chart is.</summary>
    internal static ChartView Above { get; } = new(90, 0, 0, false);

    /// <summary>Creates a view from the numbers of a file, with those out of range at the end of it.</summary>
    internal static ChartView Create(double rotationX, double rotationY, double perspective, bool isRightAngle)
    {
        (double x, double y, double p) = (Clamp(rotationX, -90, 90), Clamp(rotationY, 0, 360), Clamp(perspective, 0, MaxPerspective));
        return new ChartView(x, y, p, isRightAngle, x != rotationX || y != rotationY || p != perspective);

        static double Clamp(double value, double least, double most)
        {
            return double.IsNaN(value) ? 0 : Math.Clamp(value, least, most);
        }
    }

    /// <summary>Gets the sine and the cosine of the rotation; whole quarters are exact.</summary>
    internal (double Sin, double Cos) GetTurn()
    {
        return SinCos(RotationY);
    }

    /// <summary>Gets the sine and the cosine of the elevation.</summary>
    internal (double Sin, double Cos) GetElevation()
    {
        return SinCos(RotationX);
    }

    private static (double Sin, double Cos) SinCos(double degrees)
    {
        return degrees switch
        {
            0 or 360 => (0, 1),
            90 => (1, 0),
            180 => (0, -1),
            270 => (-1, 0),
            -90 => (-1, 0),
            _ => DeterministicMath.SinCos(degrees * Math.PI / 180),
        };
    }
}

/// <summary>
/// Projects a 3D chart onto its plot area (T17.14.01, RR-CHR-150). The formulas were fitted to the pictures of PowerPoint: the view fits what is drawn into the
/// field of view of the camera for the width and the height apart, and the farther of the two cameras is taken.
/// </summary>
internal sealed class ChartProjection
{
    // The part of the plot area that a rotated scene fills, and the points that one with right angles leaves free.
    private const double Margin = 35.0 / 36;
    private const double RightAngleMarginX = 6;
    private const double RightAngleMarginY = 4;
    private readonly ScenePoint _right;
    private readonly ScenePoint _up;
    private readonly ScenePoint _away;
    private readonly double _scale;
    private readonly double _distance;
    private readonly double _shiftX;
    private readonly double _shiftY;
    private readonly double _centerX;
    private readonly double _centerY;

    private ChartProjection(ChartView view, ScenePoint right, ScenePoint up, ScenePoint away, double scale, double distance, double shiftX, double shiftY, ChartRect area)
    {
        View = view;
        (_right, _up, _away) = (right, up, away);
        (_scale, _distance, _shiftX, _shiftY) = (scale, distance, shiftX, shiftY);
        (_centerX, _centerY) = (area.CenterX, area.CenterY);
    }

    internal ChartView View { get; }

    /// <summary>Gets the points that a unit of the space is long, where there is no perspective, and at the middle of the scene otherwise.</summary>
    internal double Scale => _distance > 0 ? _scale / _distance : _scale;

    /// <summary>Finds the projection that fits points into an area.</summary>
    internal static ChartProjection Fit(ChartView view, ReadOnlySpan<ScenePoint> points, ChartRect area)
    {
        ArgumentNullException.ThrowIfNull(view);
        (double sinX, double cosX) = view.GetElevation();
        (double sinY, double cosY) = view.GetTurn();
        if (view.IsRightAngle)
        {
            var across = new ScenePoint(1, 0, sinY);
            var upwards = new ScenePoint(0, 1, sinX);
            (double left, double right, double bottom, double top) = GetBounds(points, across, upwards);
            double size = Math.Min(Share(Math.Max(0, area.Width - RightAngleMarginX), right - left), Share(Math.Max(0, area.Height - RightAngleMarginY), top - bottom));
            return new ChartProjection(view, across, upwards, new ScenePoint(-sinY, -sinX, 1).Normalize(), size, 0, -(left + right) / 2, -(bottom + top) / 2, area);
        }

        var x = new ScenePoint(cosY, 0, sinY);
        var y = new ScenePoint(-sinX * sinY, cosX, sinX * cosY);
        var z = new ScenePoint(-cosX * sinY, -sinX, cosX * cosY);
        if (view.Perspective <= 0)
        {
            (double left, double right, double bottom, double top) = GetBounds(points, x, y);
            double size = Math.Min(Share(Margin * area.Width, right - left), Share(Margin * area.Height, top - bottom));
            return new ChartProjection(view, x, y, z, size, 0, -(left + right) / 2, -(bottom + top) / 2, area);
        }

        (double sin, double cos) = DeterministicMath.SinCos(view.Perspective / 4 * Math.PI / 180);
        double focus = area.Height / 2 * cos / sin;
        (double shiftX, double distanceX) = FitSide(points, x, z, Margin * area.Width / 2 / focus);
        (double shiftY, double distanceY) = FitSide(points, y, z, Margin * area.Height / 2 / focus);
        return new ChartProjection(view, x, y, z, focus, Math.Max(distanceX, distanceY), shiftX, shiftY, area);

        static double Share(double length, double size)
        {
            return size > 0 ? length / size : 0;
        }
    }

    /// <summary>Gets where a point is in the chart.</summary>
    internal ChartPlace Project(ScenePoint point)
    {
        double scale = _scale;
        if (_distance > 0)
        {
            // What is beside the camera is far out of the picture. Nothing of the scene is, and this keeps the numbers finite.
            scale /= Math.Max(_distance + _away.Dot(point), 1e-9 * _distance);
        }

        return new ChartPlace(_centerX + ((_right.Dot(point) + _shiftX) * scale), _centerY - ((_up.Dot(point) + _shiftY) * scale));
    }

    /// <summary>Gets how far a point is from the camera; only differences count.</summary>
    internal double GetDepth(ScenePoint point)
    {
        return _away.Dot(point);
    }

    /// <summary>Gets the direction from a point to the camera, with any length.</summary>
    internal ScenePoint ToCamera(ScenePoint from)
    {
        return _distance > 0
            ? (_right * (-_shiftX - _right.Dot(from))) + (_up * (-_shiftY - _up.Dot(from))) + (_away * (-_distance - _away.Dot(from)))
            : _away * -1;
    }

    /// <summary>Tells whether the camera sees the outer side of a face.</summary>
    internal bool IsFacing(ScenePoint onFace, ScenePoint normal)
    {
        return ToCamera(onFace).Normalize().Dot(normal) > 1e-9;
    }

    /// <summary>Turns a direction into the space of the camera: right, up and away. Without perspective, a view with right angles turns nothing.</summary>
    internal ScenePoint Turn(ScenePoint direction)
    {
        return View.IsRightAngle ? direction : new ScenePoint(_right.Dot(direction), _up.Dot(direction), _away.Dot(direction));
    }

    private static (double Left, double Right, double Bottom, double Top) GetBounds(ReadOnlySpan<ScenePoint> points, ScenePoint right, ScenePoint up)
    {
        (double minX, double maxX, double minY, double maxY) = (double.PositiveInfinity, double.NegativeInfinity, double.PositiveInfinity, double.NegativeInfinity);
        foreach (ScenePoint point in points)
        {
            (double x, double y) = (right.Dot(point), up.Dot(point));
            (minX, maxX) = (Math.Min(minX, x), Math.Max(maxX, x));
            (minY, maxY) = (Math.Min(minY, y), Math.Max(maxY, y));
        }

        return points.IsEmpty ? default : (minX, maxX, minY, maxY);
    }

    // The nearest camera that has all points inside of its field of view, whose half is an angle with the given tangent.
    private static (double Shift, double Distance) FitSide(ReadOnlySpan<ScenePoint> points, ScenePoint side, ScenePoint away, double tangent)
    {
        double high = double.NegativeInfinity;
        double low = double.NegativeInfinity;
        foreach (ScenePoint point in points)
        {
            (double place, double depth) = (side.Dot(point), away.Dot(point) * tangent);
            high = Math.Max(high, place - depth);
            low = Math.Max(low, -place - depth);
        }

        return points.IsEmpty || !(tangent > 0) ? (0, 1) : ((low - high) / 2, (high + low) / 2 / tangent);
    }
}
