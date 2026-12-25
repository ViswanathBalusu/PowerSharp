// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>The values of <c>/ListNumbering</c> (ISO 32000-1 Table 347).</summary>
internal enum PdfListNumbering
{
    /// <summary>No numbering, or a mark without a name.</summary>
    None = 0,

    /// <summary>A filled circle.</summary>
    Disc,

    /// <summary>An open circle.</summary>
    Circle,

    /// <summary>A filled square.</summary>
    Square,

    /// <summary>1, 2, 3.</summary>
    Decimal,

    /// <summary>I, II, III.</summary>
    UpperRoman,

    /// <summary>i, ii, iii.</summary>
    LowerRoman,

    /// <summary>A, B, C.</summary>
    UpperAlpha,

    /// <summary>a, b, c.</summary>
    LowerAlpha,
}

/// <summary>
/// Writes the attributes of a structure element (spec 27 FR-PDF-335, FR-PDF-337, FR-PDF-338, FR-PDF-347, SR-PDF-100): title, language, alternate
/// and actual text, and the attribute objects of the Layout, Table and List owners.
/// </summary>
/// <remarks>
/// When a tag does not give the scope of a header cell or the numbering of a list, they follow from the tree: a header cell in the first row of its
/// table heads a column and any other one a row, and the labels of the items give the numbering.
/// </remarks>
/// <param name="writeLayout">Whether figures, formulas and tables have a Layout attribute object with their bounds.</param>
/// <param name="pdf20">Whether the file is PDF 2.0, in which a list with marks that have no name is <c>Unordered</c> (ISO 32000-2 Table 382).</param>
internal sealed class StructureAttributeWriter(bool writeLayout = true, bool pdf20 = false)
{
    /// <summary>Writes the entries into the open dictionary of the element.</summary>
    /// <param name="values">The dictionary.</param>
    /// <param name="element">The element.</param>
    /// <param name="documentLanguage">The language of the document, or <see langword="null"/>.</param>
    public void Write(PdfValueWriter values, PdfStructureElement element, string? documentLanguage)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(element);
        StructureTag tag = element.Tag;
        WriteText(values, "T"u8, tag.Title);
        if (tag.Language is { Length: > 0 } language && !string.Equals(language, element.Parent?.Language ?? documentLanguage, StringComparison.OrdinalIgnoreCase))
        {
            WriteText(values, "Lang"u8, language);
        }

        // An empty alternate text says that none is needed, which a figure in the tree cannot say.
        WriteText(values, "Alt"u8, tag.AlternateText);
        WriteText(values, "ActualText"u8, tag.ActualText);
        switch (tag.Role)
        {
            case StructureRole.Figure or StructureRole.Formula or StructureRole.Table when writeLayout && tag.BoundingBox is { } box && element.Page != 0:
                WriteBounds(values, box, element.PageHeight);
                break;
            case StructureRole.TH:
                BeginAttributes(values, "Table"u8);
                values.WriteName("Scope"u8);
                values.WriteName((tag.HeaderScope ?? (HeadsColumn(element) ? TableHeaderScope.Column : TableHeaderScope.Row)).ToString());
                WriteSpans(values, tag);
                values.EndDictionary();
                break;
            case StructureRole.TD when tag.RowSpan > 1 || tag.ColumnSpan > 1:
                BeginAttributes(values, "Table"u8);
                WriteSpans(values, tag);
                values.EndDictionary();
                break;
            case StructureRole.L:
                BeginAttributes(values, "List"u8);
                values.WriteName("ListNumbering"u8);
                values.WriteName(GetListNumbering(element));
                values.EndDictionary();
                break;
            default:
                break;
        }
    }

    /// <summary>Gets the numbering that the labels of a list show (spec 27 section 6.11 step 6).</summary>
    /// <param name="labels">The texts of the labels, in the order of the items.</param>
    /// <returns>The numbering; <see cref="PdfListNumbering.None"/> for a mark without a name and for a list without labels.</returns>
    public static PdfListNumbering GetListNumbering(IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        PdfListNumbering result = PdfListNumbering.None;
        for (int i = 0; i < labels.Count; i++)
        {
            PdfListNumbering next = GetNumbering(labels[i].AsSpan().Trim(), result);
            if (i > 0 && result is PdfListNumbering.LowerRoman or PdfListNumbering.UpperRoman && next is PdfListNumbering.LowerAlpha or PdfListNumbering.UpperAlpha)
            {
                // "i" was a letter after all when "j" follows it.
                result = next;
            }
            else if (i == 0)
            {
                result = next;
            }
            else if (next != result)
            {
                return PdfListNumbering.None;
            }
        }

        return result;
    }

    private static PdfListNumbering GetNumbering(ReadOnlySpan<char> label, PdfListNumbering before)
    {
        if (label.Length == 1)
        {
            switch (label[0])
            {
                case '\u2022':
                    return PdfListNumbering.Disc;
                case '\u25CB':
                    return PdfListNumbering.Circle;
                case '\u25A0' or '\u25AA':
                    return PdfListNumbering.Square;
                default:
                    break;
            }
        }

        ReadOnlySpan<char> number = label.Trim("().");
        if (number.IsEmpty)
        {
            return PdfListNumbering.None;
        }

        if (number.IndexOfAnyExceptInRange('0', '9') < 0)
        {
            return PdfListNumbering.Decimal;
        }

        // The numbering schemes always put a period or a parenthesis after letters; a letter alone is a mark, as the "o" of Courier New is.
        bool lower = number.IndexOfAnyExceptInRange('a', 'z') < 0;
        if (number.Length == label.Length || (!lower && number.IndexOfAnyExceptInRange('A', 'Z') >= 0))
        {
            return PdfListNumbering.None;
        }

        bool isRoman = number.IndexOfAnyExcept(lower ? "ivxlcdm" : "IVXLCDM") < 0;
        bool isAlphabetic = number.IndexOfAnyExcept(number[0]) < 0;
        bool roman = before switch
        {
            PdfListNumbering.LowerRoman or PdfListNumbering.UpperRoman => isRoman,
            PdfListNumbering.LowerAlpha or PdfListNumbering.UpperAlpha => !isAlphabetic,
            _ => isRoman && (number.Length > 1 || number[0] is 'i' or 'I' or 'v' or 'V' or 'x' or 'X'),
        };
        return roman ? (lower ? PdfListNumbering.LowerRoman : PdfListNumbering.UpperRoman)
            : isAlphabetic ? (lower ? PdfListNumbering.LowerAlpha : PdfListNumbering.UpperAlpha)
            : PdfListNumbering.None;
    }

    // ISO 14289-2 section 8.2.5.25: a list whose items have labels must not say that it has no numbering.
    private string GetListNumbering(PdfStructureElement list)
    {
        List<string> labels = GetLabels(list);
        string numbering = list.Tag.ListNumbering?.ToString() ?? GetListNumbering(labels).ToString();
        return pdf20 && labels.Count > 0 && numbering == nameof(PdfListNumbering.None) ? "Unordered" : numbering;
    }

    private static List<string> GetLabels(PdfStructureElement list)
    {
        List<string> labels = [];
        foreach (StructureKid item in list.Kids)
        {
            if (item.Element is not { Role: StructureRole.LI } listItem)
            {
                continue;
            }

            foreach (StructureKid part in listItem.Kids)
            {
                if (part.Element is { Label: { } label } element)
                {
                    labels.Add(element.Tag.ActualText ?? label.ToString());
                    break;
                }
            }
        }

        return labels;
    }

    private static bool HeadsColumn(PdfStructureElement cell)
    {
        if (cell.Parent is not { Role: StructureRole.TR, Parent: { } table } row)
        {
            return true;
        }

        foreach (StructureKid kid in table.Kids)
        {
            if (kid.Element is { Role: StructureRole.TR } first)
            {
                return first == row;
            }
        }

        return true;
    }

    // A span of 1 is the default.
    private static void WriteSpans(PdfValueWriter values, StructureTag tag)
    {
        if (tag.RowSpan > 1)
        {
            values.WriteName("RowSpan"u8);
            values.WriteInteger(tag.RowSpan.Value);
        }

        if (tag.ColumnSpan > 1)
        {
            values.WriteName("ColSpan"u8);
            values.WriteInteger(tag.ColumnSpan.Value);
        }
    }

    // Page space has its origin at the top, default user space at the bottom.
    private static void WriteBounds(PdfValueWriter values, RectangleF box, double pageHeight)
    {
        BeginAttributes(values, "Layout"u8);
        values.WriteName("BBox"u8);
        values.BeginArray();
        values.WriteReal(box.Left);
        values.WriteReal(pageHeight - box.Bottom);
        values.WriteReal(box.Right);
        values.WriteReal(pageHeight - box.Top);
        values.EndArray();
        values.EndDictionary();
    }

    private static void BeginAttributes(PdfValueWriter values, ReadOnlySpan<byte> owner)
    {
        values.WriteName("A"u8);
        values.BeginDictionary();
        values.WriteName("O"u8);
        values.WriteName(owner);
    }

    private static void WriteText(PdfValueWriter values, ReadOnlySpan<byte> key, string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            values.WriteName(key);
            values.WriteTextString(text);
        }
    }
}
