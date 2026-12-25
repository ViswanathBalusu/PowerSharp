// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>The <c>SlideLayoutType</c> values of <c>SlideAtom.geom</c> ([MS-PPT] 2.13.25).</summary>
internal enum PptSlideGeometry : uint
{
    /// <summary><c>SL_TitleSlide</c>.</summary>
    TitleSlide = 0x00,

    /// <summary><c>SL_TitleBody</c>.</summary>
    TitleBody = 0x01,

    /// <summary><c>SL_MasterTitle</c>.</summary>
    MasterTitle = 0x02,

    /// <summary><c>SL_TitleOnly</c>.</summary>
    TitleOnly = 0x07,

    /// <summary><c>SL_TwoColumns</c>.</summary>
    TwoColumns = 0x08,

    /// <summary><c>SL_TwoRows</c>.</summary>
    TwoRows = 0x09,

    /// <summary><c>SL_ColumnTwoRows</c>.</summary>
    ColumnTwoRows = 0x0A,

    /// <summary><c>SL_TwoRowsColumn</c>.</summary>
    TwoRowsColumn = 0x0B,

    /// <summary><c>SL_TwoColumnsRow</c>.</summary>
    TwoColumnsRow = 0x0D,

    /// <summary><c>SL_FourObjects</c>.</summary>
    FourObjects = 0x0E,

    /// <summary><c>SL_BigObject</c>.</summary>
    BigObject = 0x0F,

    /// <summary><c>SL_Blank</c>.</summary>
    Blank = 0x10,

    /// <summary><c>SL_VerticalTitleBody</c>.</summary>
    VerticalTitleBody = 0x11,

    /// <summary><c>SL_VerticalTwoRows</c>.</summary>
    VerticalTwoRows = 0x12,
}

/// <summary>One row of the layout table.</summary>
/// <param name="Geometry">The <c>geom</c> value.</param>
/// <param name="Type">The layout type.</param>
/// <param name="Name">The name PowerPoint gives to a layout of this type.</param>
/// <param name="Placeholders">The placement IDs of the placeholders, in order.</param>
internal sealed record SlideLayoutRow(PptSlideGeometry Geometry, SlideLayoutType Type, string Name, byte[] Placeholders);

/// <summary>
/// The layouts of <c>SlideAtom.geom</c> and <c>rgPlaceholderTypes</c> (spec 22 table 5.2.3, SR-PPT-020). The types and names are those of the layouts that
/// PowerPoint 16.0 made when it converted a file without round-trip records that has one slide per row; a slide with one or two body placeholders gets the
/// content layouts (<c>obj</c>, <c>twoObj</c>) there, not <c>tx</c> and <c>twoColTx</c>.
/// </summary>
internal static class SlideLayoutMap
{
    private const int MaxPlaceholders = 8;
    private const byte T = 0x0D;
    private const byte B = 0x0E;
    private const byte VT = 0x11;
    private const byte VB = 0x12;
    private const byte O = 0x13;
    private const byte C = 0x14;
    private const byte Tbl = 0x15;
    private const byte A = 0x16;
    private const byte G = 0x17;
    private const byte M = 0x18;

    // The first row of a type is the one its reverse lookup gives.
    private static readonly SlideLayoutRow[] s_rows =
    [
        new(PptSlideGeometry.TitleSlide, SlideLayoutType.Title, "Title Slide", [0x0F, 0x10]),
        new(PptSlideGeometry.TitleBody, SlideLayoutType.SingleObject, "Title and Content", [T, O]),
        new(PptSlideGeometry.TitleBody, SlideLayoutType.SingleObject, "Title and Content", [T, B]),
        new(PptSlideGeometry.TitleBody, SlideLayoutType.VerticalText, "Title and Vertical Text", [T, VB]),
        new(PptSlideGeometry.TitleBody, SlideLayoutType.Table, "Title and Table", [T, Tbl]),
        new(PptSlideGeometry.TitleBody, SlideLayoutType.Chart, "Title and Chart", [T, C]),
        new(PptSlideGeometry.TitleBody, SlideLayoutType.Diagram, "Title and Diagram or Organization Chart", [T, G]),
        new(PptSlideGeometry.TitleOnly, SlideLayoutType.TitleOnly, "Title Only", [T]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.TwoObjects, "Two Content", [T, O, O]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.TwoObjects, "Two Content", [T, B, B]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.TextAndChart, "Title, Text and Chart", [T, B, C]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.ChartAndText, "Title, Chart and Text", [T, C, B]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.TextAndClipArt, "Title, Text and Clip Art", [T, B, A]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.ClipArtAndText, "Title, Clip Art and Text", [T, A, B]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.TextAndObject, "Title, Text, and Content", [T, B, O]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.ObjectAndText, "Title, Content and Text", [T, O, B]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.TextAndMedia, "Title, Text and Media Clip", [T, B, M]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.MediaAndText, "Title, Media Clip and Text", [T, M, B]),
        new(PptSlideGeometry.TwoColumns, SlideLayoutType.ClipArtAndVerticalText, "Title, Clip Art and Vertical Text", [T, A, VB]),
        new(PptSlideGeometry.TwoRows, SlideLayoutType.ObjectOverText, "Title and Content Over Text", [T, O, B]),
        new(PptSlideGeometry.TwoRows, SlideLayoutType.TextOverObject, "Title and Text Over Content", [T, B, O]),
        new(PptSlideGeometry.ColumnTwoRows, SlideLayoutType.TextAndTwoObjects, "Title, Text, and 2 Content", [T, B, O, O]),
        new(PptSlideGeometry.ColumnTwoRows, SlideLayoutType.ObjectAndTwoObjects, "Title, Content, and 2 Content", [T, O, O, O]),
        new(PptSlideGeometry.TwoRowsColumn, SlideLayoutType.TwoObjectsAndText, "Title, 2 Content and Text", [T, O, O, B]),
        new(PptSlideGeometry.TwoRowsColumn, SlideLayoutType.TwoObjectsAndObject, "Title, 2 Content and Content", [T, O, O, O]),
        new(PptSlideGeometry.TwoColumnsRow, SlideLayoutType.TwoObjectsOverText, "Title and 2 Content Over Text", [T, O, O, B]),
        new(PptSlideGeometry.FourObjects, SlideLayoutType.FourObjects, "Title and 4 Content", [T, O, O, O, O]),
        new(PptSlideGeometry.BigObject, SlideLayoutType.ObjectOnly, "Content", [O]),
        new(PptSlideGeometry.Blank, SlideLayoutType.Blank, "Blank", []),
        new(PptSlideGeometry.VerticalTitleBody, SlideLayoutType.VerticalTitleAndText, "Vertical Title and Text", [VT, VB]),
        new(PptSlideGeometry.VerticalTwoRows, SlideLayoutType.VerticalTitleAndTextOverChart, "Vertical Title and Text Over Chart", [VT, VB, C]),
    ];

    /// <summary>Gets the rows.</summary>
    internal static ReadOnlySpan<SlideLayoutRow> Rows => s_rows;

    /// <summary>Finds the row of a slide.</summary>
    /// <param name="geometry">The <c>geom</c> value.</param>
    /// <param name="placeholders">The placement IDs without the empty entries at the end.</param>
    /// <returns>The row, or <see langword="null"/> when the combination is not in the table.</returns>
    internal static SlideLayoutRow? Find(uint geometry, ReadOnlySpan<byte> placeholders)
    {
        foreach (SlideLayoutRow row in s_rows)
        {
            if ((uint)row.Geometry == geometry && placeholders.SequenceEqual(row.Placeholders))
            {
                return row;
            }
        }

        // The title master uses the title geometry with the placement IDs of a master.
        return geometry == (uint)PptSlideGeometry.MasterTitle ? s_rows[0] : null;
    }

    /// <summary>Finds the row a layout type is written with.</summary>
    /// <param name="type">The layout type.</param>
    /// <returns>The row, or <see langword="null"/> when the binary format has no geometry for the type.</returns>
    internal static SlideLayoutRow? Find(SlideLayoutType type)
    {
        return Array.Find(s_rows, row => row.Type == type);
    }

    /// <summary>
    /// Finds the row that a layout is written with (FR-PPT-317, spec 22 section 5.2): the row of its type, or for a type without one the row whose placeholders are nearest,
    /// first by their number and then by their kinds at the same places. The first of equal rows wins.
    /// </summary>
    /// <param name="type">The type of the layout.</param>
    /// <param name="placeholders">The placement IDs of the placeholders of the layout as a slide has them, without date, footer and slide number.</param>
    /// <returns>The row.</returns>
    internal static SlideLayoutRow FindNearest(SlideLayoutType type, ReadOnlySpan<byte> placeholders)
    {
        if (Find(type) is { } exact)
        {
            return exact;
        }

        SlideLayoutRow best = s_rows[0];
        int bestDistance = int.MaxValue;
        foreach (SlideLayoutRow row in s_rows)
        {
            int distance = Math.Abs(row.Placeholders.Length - placeholders.Length) * (MaxPlaceholders + 1);
            for (int i = 0; i < Math.Min(placeholders.Length, row.Placeholders.Length); i++)
            {
                distance += row.Placeholders[i] == placeholders[i] ? 0 : 1;
            }

            if (distance < bestDistance)
            {
                (best, bestDistance) = (row, distance);
            }
        }

        return best;
    }
}
