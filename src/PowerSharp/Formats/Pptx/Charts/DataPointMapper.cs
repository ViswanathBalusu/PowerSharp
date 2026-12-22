// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:dPt</c> (table 5.6.1, SR-CHM-050).</summary>
internal static class DataPointMapper
{
    private static readonly ChartSchema s_point = new("idx", "invertIfNegative", "marker", "bubble3D", "explosion", "spPr", "pictureOptions");

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="points">Gets the point, unless it declares nothing or an earlier one has its index.</param>
    public static void Read(ChartReadContext content, Dictionary<int, DataPointFormat> points)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(points);
        string path = content.Reader.Path.ToString();
        var point = new DataPointFormat(-1);
        int? index = null;
        Marker? marker = null;
        int? explosion = null;
        bool? invert = null;
        bool? bubble3D = null;
        PictureOptions? picture = null;
        content.ReadElement(point, name =>
        {
            switch (name)
            {
                case "idx":
                    index = content.ReadIndex(point);
                    return true;
                case "invertIfNegative":
                    invert = content.ReadBoolean(point);
                    return true;
                case "marker":
                    marker = MarkerMapper.Read(content);
                    return true;
                case "bubble3D":
                    bubble3D = content.ReadBoolean(point);
                    return true;
                case "explosion":
                    explosion = content.ReadIndex(point) ?? 0;
                    return true;
                case "spPr":
                    return content.ReadFormat(point.Format);
                case "pictureOptions":
                    picture = PictureOptionsMapper.Read(content, point);
                    return true;
                default:
                    return false;
            }
        });
        point.Load(marker, explosion, invert, bubble3D, picture);
        if (index is not { } position || points.ContainsKey(position))
        {
            content.Report(ChartDiagnostics.InvalidChartValue, path);
            return;
        }

        point.LoadIndex(position);
        if (((ISparseChartElement)point).IsDeclared)
        {
            points.Add(position, point);
        }
    }

    /// <summary>Adds the elements of a series.</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series.</param>
    public static void Add(ChartChildren children, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(series);
        foreach (DataPointFormat point in series.PointFormats)
        {
            children.Element("dPt", point, s_point, own =>
            {
                own.Integer("idx", point.Index);
                if (point.InvertIfNegative is { } invert)
                {
                    own.Boolean("invertIfNegative", invert);
                }

                MarkerMapper.Add(own, point.Marker);
                if (point.Bubble3D is { } bubble3D)
                {
                    own.Boolean("bubble3D", bubble3D);
                }

                if (point.Explosion is { } explosion)
                {
                    own.Integer("explosion", explosion);
                }

                own.Format(point.Format);
                PictureOptionsMapper.Add(own, point.PictureOptions);
            });
        }
    }
}
