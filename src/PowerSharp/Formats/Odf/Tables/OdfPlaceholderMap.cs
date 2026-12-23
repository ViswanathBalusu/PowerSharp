// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>One row of the class table: a <c>presentation:class</c> and the placeholder type it stands for.</summary>
/// <param name="Class">The value of <c>presentation:class</c> or <c>presentation:object</c>.</param>
/// <param name="Type">The placeholder type.</param>
internal readonly record struct OdfPlaceholderRow(string Class, PlaceholderType Type);

/// <summary>
/// Table 5.2 of spec 23 (FR-ODP-088, SR-ODP-030): <c>presentation:class</c> to placeholder type and back, and the boxes of the AutoLayout table. The types of a
/// layout as a whole come from <see cref="OdfAutoLayoutTable"/>, which the writer uses too.
/// </summary>
internal static class OdfPlaceholderMap
{
    private static readonly OdfPlaceholderRow[] s_rows =
    [
        new("title", PlaceholderType.Title),
        new("subtitle", PlaceholderType.Subtitle),
        new("outline", PlaceholderType.Body),
        new("text", PlaceholderType.Body),
        new("graphic", PlaceholderType.Picture),
        new("object", PlaceholderType.Object),
        new("chart", PlaceholderType.Chart),
        new("table", PlaceholderType.Table),
        new("orgchart", PlaceholderType.Diagram),
        new("page", PlaceholderType.SlideImage),
        new("notes", PlaceholderType.Body),
        new("header", PlaceholderType.Header),
        new("footer", PlaceholderType.Footer),
        new("date-time", PlaceholderType.DateTime),
        new("page-number", PlaceholderType.SlideNumber),
        new("handout", PlaceholderType.SlideImage),
    ];

    /// <summary>Gets the rows, in the order of the specification.</summary>
    public static IReadOnlyList<OdfPlaceholderRow> Rows => s_rows;

    /// <summary>Finds the placeholder type of a class.</summary>
    /// <param name="presentationClass">The class.</param>
    /// <param name="onTitleLayout">Whether the page has a title layout, where the title is a centered title.</param>
    /// <param name="type">The type.</param>
    /// <returns><see langword="false"/> for a value that is not in the table.</returns>
    public static bool TryGetType(string? presentationClass, bool onTitleLayout, out PlaceholderType type)
    {
        foreach (OdfPlaceholderRow row in s_rows)
        {
            if (string.Equals(row.Class, presentationClass, StringComparison.Ordinal))
            {
                type = onTitleLayout && row.Type == PlaceholderType.Title ? PlaceholderType.CenteredTitle : row.Type;
                return true;
            }
        }

        type = PlaceholderType.Unknown;
        return false;
    }

    /// <summary>Finds the class that the writer gives a placeholder type: the inverse of <see cref="TryGetType"/> on the types it produces.</summary>
    /// <param name="type">The type.</param>
    /// <param name="onNotesPage">Whether the placeholder is on a notes page, where the body has the class <c>notes</c>.</param>
    /// <returns>The class.</returns>
    public static string GetClass(PlaceholderType type, bool onNotesPage = false)
    {
        return MasterPageWriter.ClassOf(type, onNotesPage);
    }

    /// <summary>
    /// Reads the kind of a box of a presentation page layout. LibreOffice writes <c>vertical_title</c> and <c>vertical_outline</c> for vertical text, which the
    /// standard does not list (observed in a document made with version 26.8); a <c>text</c> box counts as an outline.
    /// </summary>
    /// <param name="value">The value of <c>presentation:object</c>.</param>
    /// <param name="vertical">Whether the text of the box is vertical.</param>
    /// <returns>The class.</returns>
    public static string NormalizeObject(string value, out bool vertical)
    {
        ArgumentNullException.ThrowIfNull(value);
        vertical = value is "vertical_title" or "vertical_outline";
        return value switch
        {
            "vertical_title" => "title",
            "vertical_outline" or "text" => "outline",
            _ => value,
        };
    }
}

/// <summary>
/// Where the placeholders of an AutoLayout row are when the document gives no usable box: between the title and the outline of the master. The proportions are
/// measured in the slides of a document that LibreOffice 26.8 made with each of its layouts (content area 25.199 cm by 9.134 cm): two columns are 48.8 % of
/// the width each, the second one starting at 51.244 %; two rows are 47.69 % of the height each, the second one starting at 52.233 %; a vertical title takes
/// 13.913 % of the width at the right edge and leaves 77.777 % for the text.
/// </summary>
internal static class OdfAutoLayoutGeometry
{
    private const long Whole = 100_000;
    private const long ColumnWidth = 48_800;
    private const long SecondColumn = 51_244;
    private const long RowHeight = 47_690;
    private const long SecondRow = 52_233;
    private const long VerticalTitleWidth = 13_913;
    private const long VerticalTextWidth = 77_777;

    /// <summary>Gives the box of a placeholder of a layout.</summary>
    /// <param name="row">The row of the AutoLayout table.</param>
    /// <param name="position">The position of the placeholder among the title, subtitle, outline and object placeholders of the layout.</param>
    /// <param name="count">How many of them the layout has.</param>
    /// <param name="hasTitle">Whether the first one is a title.</param>
    /// <param name="title">The title box of the master.</param>
    /// <param name="area">The outline box of the master.</param>
    /// <returns>The box.</returns>
    public static Rect2D Place(AutoLayoutEntry row, int position, int count, bool hasTitle, Rect2D title, Rect2D area)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        if (row.Id == OdfAutoLayoutTable.VerticalTitleAndText)
        {
            var whole = Rect2D.Union(title, area);
            return position == 0
                ? new Rect2D(whole.Right - Part(whole.Width, VerticalTitleWidth), whole.Y, Part(whole.Width, VerticalTitleWidth), whole.Height)
                : new Rect2D(whole.X, whole.Y, Part(whole.Width, VerticalTextWidth), whole.Height);
        }

        if (hasTitle && position == 0)
        {
            return title;
        }

        int content = hasTitle ? position - 1 : position;
        Rect2D left = Column(area, 0);
        Rect2D right = Column(area, 1);
        switch (row.Id)
        {
            case OdfAutoLayoutTable.TwoText:
            case OdfAutoLayoutTable.TextAndChart:
            case OdfAutoLayoutTable.TextAndPicture:
            case OdfAutoLayoutTable.ChartAndText:
            case OdfAutoLayoutTable.PictureAndText:
            case OdfAutoLayoutTable.TextAndObject:
            case OdfAutoLayoutTable.ObjectAndText:
            case OdfAutoLayoutTable.TwoObjects:
                return content == 0 ? left : right;
            case OdfAutoLayoutTable.TextAndTwoObjects:
                return content == 0 ? left : Row(right, content - 1);
            case OdfAutoLayoutTable.TwoObjectsAndText:
                return content == 2 ? right : Row(left, content);
            case OdfAutoLayoutTable.TextOverObject:
            case OdfAutoLayoutTable.ObjectOverText:
                return Row(area, content);
            case OdfAutoLayoutTable.TwoObjectsOverText:
                return content == 2 ? Row(area, 1) : Row(content == 0 ? left : right, 0);
            case OdfAutoLayoutTable.FourObjects:
                return Row((content & 1) == 0 ? left : right, content >> 1);
            case OdfAutoLayoutTable.Custom:
                return Grid(area, content, hasTitle ? count - 1 : count);
            default:
                return area;
        }
    }

    // Anything the table has no picture of: a grid of at most two rows, filled row by row.
    private static Rect2D Grid(Rect2D area, int index, int count)
    {
        if (count <= 1)
        {
            return area;
        }

        int columns = count <= 3 ? count : (count + 1) / 2;
        Length width = new(area.Width.Emu / columns);
        Rect2D line = count <= 3 ? area : Row(area, index / columns);
        return new Rect2D(line.X + (width * (index % columns)), line.Y, width, line.Height);
    }

    private static Rect2D Column(Rect2D area, int index)
    {
        return new Rect2D(index == 0 ? area.X : area.X + Part(area.Width, SecondColumn), area.Y, Part(area.Width, ColumnWidth), area.Height);
    }

    private static Rect2D Row(Rect2D area, int index)
    {
        return new Rect2D(area.X, index == 0 ? area.Y : area.Y + Part(area.Height, SecondRow), area.Width, Part(area.Height, RowHeight));
    }

    private static Length Part(Length length, long part)
    {
        return new Length((long)Values.OdfValueSupport.RoundDivide((Int128)length.Emu * part, Whole));
    }
}
