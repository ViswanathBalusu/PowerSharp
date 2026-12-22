// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:view3D</c>, <c>c:floor</c>, <c>c:sideWall</c> and <c>c:backWall</c> (tables 5.3.3 and 5.3.4, SR-CHM-024).</summary>
internal static class View3DMapper
{
    private static readonly ChartSchema s_view = new("rotX", "hPercent", "rotY", "depthPercent", "rAngAx", "perspective");
    private static readonly ChartSchema s_surface = new("thickness", "spPr", "pictureOptions");

    /// <summary>Reads <c>c:view3D</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="view">The view of the chart.</param>
    public static void Read(ChartReadContext content, View3D view)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(view);
        content.ReadElement(view, name =>
        {
            switch (name)
            {
                case "rotX":
                    view.RotationX = content.ReadInteger(view, 0, -90, 90);
                    return true;
                case "hPercent":
                    view.HeightPercent = content.ReadInteger(view, 100, 5, 500, allowsPercent: true);
                    return true;
                case "rotY":
                    view.RotationY = content.ReadInteger(view, 0, 0, 360);
                    return true;
                case "depthPercent":
                    view.DepthPercent = content.ReadInteger(view, 100, 20, 2000, allowsPercent: true);
                    return true;
                case "rAngAx":
                    view.RightAngleAxes = content.ReadBoolean(view);
                    return true;
                case "perspective":
                    view.Perspective = content.ReadInteger(view, 30, 0, 240);
                    return true;
                default:
                    return false;
            }
        });
    }

    /// <summary>Reads the floor or a wall.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="surface">The surface of the chart.</param>
    public static void ReadSurface(ChartReadContext content, ChartSurface surface)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(surface);
        content.ReadElement(surface, name =>
        {
            switch (name)
            {
                case "thickness":
                    surface.Thickness = content.ReadInteger(surface, 0, 0, int.MaxValue, allowsPercent: true);
                    return true;
                case "spPr":
                    return content.ReadFormat(surface.Format);
                case "pictureOptions":
                    surface.PictureOptions = PictureOptionsMapper.Read(content, surface);
                    return true;
                default:
                    return false;
            }
        });
    }

    /// <summary>Adds <c>c:view3D</c> when the file had it or a member is declared.</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="view">The view.</param>
    public static void Add(ChartChildren children, View3D view)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(view);
        bool isDeclared = view.RotationX is not null || view.RotationY is not null || view.HeightPercent is not null || view.DepthPercent is not null || view.RightAngleAxes is not null || view.Perspective is not null;
        if (!isDeclared && !children.WasRead("view3D"))
        {
            return;
        }

        children.Element("view3D", view, s_view, own =>
        {
            Add(own, "rotX", view.RotationX);
            Add(own, "hPercent", view.HeightPercent);
            Add(own, "rotY", view.RotationY);
            Add(own, "depthPercent", view.DepthPercent);
            if (view.RightAngleAxes is { } isRight)
            {
                own.Boolean("rAngAx", isRight);
            }

            Add(own, "perspective", view.Perspective);
        });
    }

    /// <summary>Adds the floor or a wall when the file had it or a member is declared.</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="name">The local name.</param>
    /// <param name="surface">The surface.</param>
    public static void AddSurface(ChartChildren children, string name, ChartSurface surface)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(surface);
        if (surface.Thickness is null && surface.PictureOptions is null && !surface.Format.IsDeclared && !children.WasRead(name))
        {
            return;
        }

        children.Element(name, surface, s_surface, own =>
        {
            Add(own, "thickness", surface.Thickness);
            own.Format(surface.Format);
            PictureOptionsMapper.Add(own, surface.PictureOptions);
        });
    }

    private static void Add(ChartChildren children, string name, int? value)
    {
        if (value is { } number)
        {
            children.Integer(name, number);
        }
    }
}
