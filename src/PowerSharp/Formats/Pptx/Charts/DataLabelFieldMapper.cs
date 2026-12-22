// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>The fields in the text of a data label: the types of <c>a:fld</c> that show a part of the label, and the identifiers of new ones (SR-CHM-054, FR-CHM-146).</summary>
internal static class DataLabelFieldMapper
{
    private static readonly (string Token, DataLabelField Field)[] s_fields =
    [
        ("VALUE", DataLabelField.Value), ("SERIESNAME", DataLabelField.SeriesName), ("CATEGORYNAME", DataLabelField.CategoryName), ("PERCENTAGE", DataLabelField.Percentage),
        ("BUBBLESIZE", DataLabelField.BubbleSize), ("CELLRANGE", DataLabelField.CellRange), ("CELLREF", DataLabelField.CellReference),
    ];

    /// <summary>Gets the part of the label that a field shows.</summary>
    /// <param name="type">The type of the field.</param>
    /// <returns>The part, or <see langword="null"/> for a field of another type, whose token the field keeps.</returns>
    public static DataLabelField? GetField(FieldType type)
    {
        foreach ((string token, DataLabelField field) in s_fields)
        {
            if (type.Token == token)
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>Gets the type of the field that shows a part of the label.</summary>
    /// <param name="field">The part.</param>
    /// <returns>The type.</returns>
    public static FieldType GetFieldType(DataLabelField field)
    {
        return new FieldType(Array.Find(s_fields, item => item.Field == field).Token);
    }

    /// <summary>
    /// Gives the fields without an identifier one that depends only on the part, the series, the point and the place of the field, so that equal decks are equal files. That is no change of the label, as with the identifiers that
    /// <see cref="TextField.Id"/> takes from the presentation.
    /// </summary>
    /// <param name="children">The children of the label.</param>
    /// <param name="label">The label.</param>
    public static void AssignIds(ChartChildren children, DataLabel label)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(label);
        if (label.Text is not { Rich: { } text })
        {
            return;
        }

        TextField[] fields = [.. text.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<TextField>()];
        if (Array.TrueForAll(fields, static field => field.HasId))
        {
            return;
        }

        var used = new HashSet<Guid>(fields.Where(static field => field.HasId).Select(static field => field.Id));
        string path = string.Create(CultureInfo.InvariantCulture, $"c:ser[{label.FindAncestor<ChartSeries>()?.Index ?? 0}]/c:dLbl[{label.Index}]");
        for (int index = 0; index < fields.Length; index++)
        {
            if (fields[index].HasId)
            {
                continue;
            }

            // A field that was written earlier can have the identifier of this place.
            int position = index;
            Guid id;
            do
            {
                id = ChartGuidFactory.Create(children.Writer.Xml.PartName, path, position);
                position += fields.Length;
            }
            while (!used.Add(id));
            fields[index].AssignId(id);
        }
    }
}
