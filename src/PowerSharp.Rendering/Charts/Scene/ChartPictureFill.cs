// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>Fills bars, walls and the floor with pictures (T17.15.06, RR-CHR-172, SR-CHR-045): one that is stretched, or a stack of them.</summary>
internal static class ChartPictureFill
{
    /// <summary>Gets what PowerPoint fills a face with that <c>c:pictureOptions</c> leaves out.</summary>
    internal static Fill Empty { get; } = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0));

    /// <summary>Gets the fill of a flat rectangle whose pictures stand on its start.</summary>
    /// <param name="scene">The chart.</param>
    /// <param name="picture">The declared fill.</param>
    /// <param name="options">How the pictures fill the rectangle.</param>
    /// <param name="width">The width of the rectangle in points.</param>
    /// <param name="height">The height of the rectangle in points.</param>
    /// <param name="isHorizontal">Whether the pictures follow each other to the right, not upwards.</param>
    /// <param name="unit">The length of the unit of <see cref="PictureFormat.StackScale"/> in points, or 0.</param>
    internal static PictureFill Get(ChartScene scene, PictureFill picture, PictureOptions? options, double width, double height, bool isHorizontal, double unit)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(picture);
        if (options is null || options.Format == PictureFormat.Stretch || !(width > 0 && height > 0) || scene.GetPictureSize(picture) is not var (natural, naturalHeight))
        {
            return picture;
        }

        // A picture is as wide as the bar, and as long as its shape or the unit asks for.
        double size = isHorizontal ? height * natural / naturalHeight : width * naturalHeight / natural;
        double length = options.Format == PictureFormat.StackScale && unit > 0 ? unit : size;
        (double scaleX, double scaleY) = isHorizontal ? (length / natural, height / naturalHeight) : (width / natural, length / naturalHeight);
        const double Least = 1e-5;
        const double Most = 20_000;
        return scaleX is < Least or > Most || scaleY is < Least or > Most
            ? picture
            : picture with { Mode = new TileMode(Length.Zero, Length.Zero, Ratio.FromFraction(scaleX), Ratio.FromFraction(scaleY), TileFlip.None, RectAlignment.BottomLeft) };
    }

    /// <summary>Draws the pictures of a face in space. Its lower edge starts at its first corner.</summary>
    internal static void DrawFace(ChartScene scene, ChartProjection projection, SolidFace face, PictureFill picture, PictureOptions options, bool isHorizontal, double unit)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(projection);
        (Vector2 right, Vector2 up, Vector2 corner, double width, double height) = GetFrame(projection, face);
        if (!(width > 0 && height > 0))
        {
            return;
        }

        // The picture is flat on the face: in the space of its own length and height it is upright.
        var toChart = new Matrix3x2(right.X / (float)width, right.Y / (float)width, -up.X / (float)height, -up.Y / (float)height, corner.X + up.X, corner.Y + up.Y);
        if (!Matrix3x2.Invert(toChart, out Matrix3x2 toFace))
        {
            return;
        }

        var path = new PathBuilder();
        for (int i = 0; i < face.Points.Length; i++)
        {
            ChartPlace place = projection.Project(face.Points[i]);
            var point = Vector2.Transform(new Vector2((float)place.X, (float)place.Y), toFace);
            _ = i == 0 ? path.MoveTo(point) : path.LineTo(point);
        }

        Fill fill = Get(scene, picture, face.Side == SolidSide.End ? null : options, width, height, isHorizontal, unit * projection.Scale);
        scene.PaintIn(path.Close().ToPath(), toChart, new ChartElementStyle(fill));
    }

    private static (Vector2 Right, Vector2 Up, Vector2 Corner, double Width, double Height) GetFrame(ChartProjection projection, SolidFace face)
    {
        (ScenePoint first, ScenePoint second, ScenePoint last) = (face.Points[0], face.Points[1], face.Points[^1]);
        double width = GetLength(second - first) * projection.Scale;
        double height = GetLength(last - first) * projection.Scale;
        ChartPlace corner = projection.Project(first);
        ChartPlace right = projection.Project(second);
        ChartPlace up = projection.Project(last);
        return (new Vector2((float)(right.X - corner.X), (float)(right.Y - corner.Y)), new Vector2((float)(up.X - corner.X), (float)(up.Y - corner.Y)), new Vector2((float)corner.X, (float)corner.Y), width, height);
    }

    private static double GetLength(ScenePoint side)
    {
        return Math.Sqrt(side.Dot(side));
    }
}
