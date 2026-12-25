// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Tables;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Writes the text of cells of a workbook into cells of a table (spec 31 FR-IMP-441, FR-IMP-442, SR-IMP-105, SR-IMP-106, SR-IMP-114).</summary>
internal sealed class CellTextMapper
{
    // Excel leaves about this much free at the left and right of the text of a cell.
    private static readonly Length s_sideMargin = new(45_720);

    // The width of a step of the indent.
    private const double IndentPoints = 9;

    private const double DefaultSize = 11;

    // Superscript and subscript as PowerPoint writes them.
    private static readonly Ratio s_superscript = Ratio.FromPercent(30);
    private static readonly Ratio s_subscript = Ratio.FromPercent(-25);

    private static readonly Rgb24 s_black = new(0, 0, 0);

    private readonly Workbook _workbook;
    private readonly WorkbookSheet _sheet;
    private readonly NumberFormatCulture _culture;
    private readonly bool _withStyles;
    private readonly double _scale;

    /// <summary>Initializes the mapper of one table.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="culture">The culture of formatted numbers, or <see langword="null"/>.</param>
    /// <param name="withStyles">Whether the look of the text is written too.</param>
    /// <param name="scale">How much larger the table is than the range.</param>
    internal CellTextMapper(Workbook workbook, WorkbookSheet sheet, CultureInfo? culture, bool withStyles, double scale)
    {
        _workbook = workbook;
        _sheet = sheet;
        _culture = culture is null ? NumberFormatCulture.Invariant : NumberFormatCulture.FromCultureInfo(culture);
        _withStyles = withStyles;
        _scale = scale;
    }

    /// <summary>Writes the text and the look of the text of a cell.</summary>
    /// <param name="target">The cell of the table.</param>
    /// <param name="address">The cell of the worksheet.</param>
    internal void Write(TableCell target, CellAddress address)
    {
        CellRecord record = default;
        _ = _sheet.Cells?.Store.TryGet(address.Row, address.Column, out record);
        WorkbookCell cell = _workbook.ReadCell(_sheet, address.Row, address.Column, _culture);
        CellStyle style = _workbook.Styles[cell.StyleIndex];
        FormattedValue shown = _workbook.FormatValue(cell.Value, _sheet, address, cell.StyleIndex, _culture);
        TextBody body = target.EnsureTextBody();
        Paragraph paragraph = body.Paragraphs[0];
        if (!_withStyles)
        {
            Append(paragraph, shown.Text, null, null);
            return;
        }

        WriteAlignment(target.Format, paragraph, style.Alignment, cell.Value.Kind, address);
        WriteFont(paragraph.EndProperties, style.Font, null);
        IReadOnlyList<SharedStringRun>? runs = FindRuns(record, address);
        if (runs is null || cell.Value.Text != shown.Text)
        {
            // A color of the number format, such as [Red], goes before that of the font.
            Rgb24? color = shown.Color?.GetRgb(_workbook.Book.Source?.Styles.IndexedColors);
            Append(paragraph, shown.Text, style.Font, color);
            return;
        }

        foreach (SharedStringRun run in runs)
        {
            Append(paragraph, run.Text, run.PropertiesXml is { } xml ? ReadFont(xml, style.Font) : style.Font, null);
        }
    }

    /// <summary>Gets the text that <see cref="Write"/> writes, with <c>\n</c> between its lines.</summary>
    /// <param name="address">The cell of the worksheet.</param>
    internal string GetText(CellAddress address)
    {
        WorkbookCell cell = _workbook.ReadCell(_sheet, address.Row, address.Column, _culture);
        return Clean(_workbook.FormatValue(cell.Value, _sheet, address, cell.StyleIndex, _culture).Text.ReplaceLineEndings("\n"));
    }

    /// <summary>Gets the alignment of a paragraph for an alignment of a cell.</summary>
    internal static TextAlignment MapHorizontal(string horizontal, CellValueKind kind)
    {
        return horizontal switch
        {
            "left" or "fill" => TextAlignment.Left,
            "center" or "centerContinuous" => TextAlignment.Center,
            "right" => TextAlignment.Right,
            "justify" => TextAlignment.Justify,
            "distributed" => TextAlignment.Distributed,
            _ => kind switch
            {
                CellValueKind.Number => TextAlignment.Right,
                CellValueKind.Boolean or CellValueKind.Error => TextAlignment.Center,
                _ => TextAlignment.Left,
            },
        };
    }

    private CellFont ReadFont(string xml, CellFont cellFont)
    {
        try
        {
            CellFont font = CellStyleTable.ReadRunFont(xml, _workbook.Book.Source!);
            return font with { Name = font.Name ?? cellFont.Name, Size = font.Size ?? cellFont.Size, Scheme = font.Name is null ? cellFont.Scheme : font.Scheme };
        }
        catch (XmlException)
        {
            return cellFont;
        }
    }

    private IReadOnlyList<SharedStringRun>? FindRuns(in CellRecord record, CellAddress address)
    {
        if (record.Value.Kind != CellValueKind.Text)
        {
            return null;
        }

        SharedStringEntry? entry = record.SharedStringIndexPlusOne > 0
            ? _workbook.Book.Source?.SharedStrings.Entries[record.SharedStringIndexPlusOne - 1]
            : _sheet.Cells?.Layout?.FindInlineString(address.Row, address.Column);
        return entry?.Runs is { Count: > 0 } runs ? runs : null;
    }

    private void WriteAlignment(CellFormat format, Paragraph paragraph, CellAlignment alignment, CellValueKind kind, CellAddress address)
    {
        format.MarginLeft = format.MarginRight = Scale(s_sideMargin);
        format.MarginTop = format.MarginBottom = Length.Zero;
        format.Anchor = alignment.Vertical switch
        {
            "center" => TextAnchor.Center,
            "bottom" => TextAnchor.Bottom,
            _ => TextAnchor.Top,
        };
        switch (alignment.TextRotation)
        {
            case 0:
                break;
            case 90:
                format.Vertical = VerticalTextKind.Vertical270;
                break;
            case 180:
                format.Vertical = VerticalTextKind.Vertical;
                break;
            case 255:
                format.Vertical = VerticalTextKind.WordArtVertical;
                break;
            default:
                _workbook.Report(DiagnosticDescriptors.WorkbookRotationApproximated, Workbook.Locate(_sheet, address));
                break;
        }

        ParagraphProperties properties = paragraph.Properties;
        properties.Alignment = MapHorizontal(alignment.Horizontal, kind);
        if (alignment.Indent > 0)
        {
            properties.MarginLeft = Scale(Length.FromPoints(alignment.Indent * IndentPoints));
        }

        if (alignment.ReadingOrder == 2)
        {
            properties.RightToLeft = true;
        }
    }

    private Length Scale(Length length)
    {
        return new Length((long)Math.Round(length.Emu * _scale, MidpointRounding.AwayFromZero));
    }

    // Line breaks of the cell become line breaks of the paragraph. Characters that XML cannot have are left out.
    private void Append(Paragraph paragraph, string text, CellFont? font, Rgb24? color)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                WriteFont(paragraph.AppendLineBreak().Properties, font, color);
            }

            string line = Clean(lines[i]);
            if (line.Length > 0)
            {
                WriteFont(paragraph.AppendRun(line).Properties, font, color);
            }
        }
    }

    private static string Clean(string text)
    {
        StringBuilder? kept = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool isPair = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            if (isPair || XmlConvert.IsXmlChar(c))
            {
                _ = kept?.Append(c);
                if (isPair)
                {
                    _ = kept?.Append(text[++i]);
                    i += kept is null ? 1 : 0;
                }
            }
            else
            {
                kept ??= new StringBuilder(text, 0, i, text.Length);
            }
        }

        return kept?.ToString() ?? text;
    }

    private void WriteFont(RunProperties properties, CellFont? font, Rgb24? color)
    {
        if (font is null)
        {
            return;
        }

        properties.Size = Length.FromPoints(Math.Clamp(Math.Round((font.Size ?? _workbook.Styles.DefaultFont.Size ?? DefaultSize) * _scale, 1, MidpointRounding.AwayFromZero), 1, 4_000));
        properties.Bold = font.Bold;
        properties.Italic = font.Italic;
        properties.Underline = font.Underline switch
        {
            CellUnderline.Single => TextUnderline.Single,
            CellUnderline.Double => TextUnderline.Double,
            _ => null,
        };
        properties.Strike = font.Strikethrough ? TextStrike.Single : null;
        properties.Baseline = font.Script switch
        {
            CellScript.Superscript => s_superscript,
            CellScript.Subscript => s_subscript,
            _ => null,
        };
        properties.Fill = Fill.Solid(ColorSpec.FromSrgb(color ?? (font.Color is { } own ? _workbook.Palette.Resolve(own, s_black) : s_black)));
        if (GetTypeface(font) is { } typeface)
        {
            var textFont = new TextFont(typeface);
            properties.Latin = textFont;
            properties.EastAsian = textFont;
            properties.ComplexScript = textFont;
        }
    }

    // The font of the workbook and not that of the presentation, so that the text is as wide as the columns were made for.
    private string? GetTypeface(CellFont font)
    {
        if (font.Name is { } name)
        {
            return name;
        }

        return font.Scheme switch
        {
            CellFontScheme.Major => _workbook.Palette.Theme.Fonts.Major.Latin.Typeface,
            CellFontScheme.Minor => _workbook.Palette.Theme.Fonts.Minor.Latin.Typeface,
            _ => _workbook.Styles.DefaultFont.Name,
        };
    }
}
